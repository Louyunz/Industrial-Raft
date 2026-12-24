#!/usr/bin/env python3
"""
Industrial Raft 依赖分析与可视化工具
====================================
静态解析 C# 源码目录与 .csproj 引用的游戏/Unity DLL 元数据，生成单文件交互式 HTML 可视化报告，
全面呈现：
  1. 内部模块/文件/类型之间的依赖关系（引用、继承/接口实现、循环依赖 SCC 检测）
  2. 对 Raft 游戏底层 (Assembly-CSharp) 的直接依赖、Harmony 补丁挂接点与反射耦合
  3. 对 Unity 引擎 (按 UnityEngine.* 子模块细分)、FMODUnity、BepInEx/0Harmony、Steamworks 的依赖
  4. 纯 C# 无引擎依赖文件识别（Headless / 单元测试友好度）与架构隔离度诊断

用法示例：
  python scripts/analyze-dependencies.py
  python scripts/analyze-dependencies.py --open
  python scripts/analyze-dependencies.py --out build/dependency-graph.html --json build/dependency-graph.json
  python scripts/analyze-dependencies.py --no-dll
"""

from __future__ import annotations

import argparse
import dataclasses
import datetime
import json
import os
import re
import struct
import sys
import webbrowser
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Sequence, Set, Tuple

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")


# =============================================================================
# 1. Pure-Python ECMA-335 (.NET PE/CLI) Metadata TypeDef Extractor
# =============================================================================

def _read_cstr(buf: bytes, offset: int) -> str:
    if offset < 0 or offset >= len(buf):
        return ""
    end = buf.find(b"\x00", offset)
    if end == -1:
        end = len(buf)
    return buf[offset:end].decode("utf-8", errors="replace")


def _rva_to_offset(rva: int, sections: List[Tuple[int, int, int, int]]) -> Optional[int]:
    for vaddr, vsize, raw_ptr, raw_size in sections:
        span = max(vsize, raw_size)
        if vaddr <= rva < vaddr + span:
            return raw_ptr + (rva - vaddr)
    return None


def extract_dotnet_typedefs(dll_path: Path) -> List[Tuple[str, str]]:
    """
    Extract (namespace, type_name) pairs from a .NET assembly's CLI TypeDef table
    using pure Python (ECMA-335). Returns [] if unreadable or non-CLI.
    """
    try:
        data = dll_path.read_bytes()
    except OSError:
        return []

    if len(data) < 0x100 or data[:2] != b"MZ":
        return []

    pe_off = struct.unpack_from("<I", data, 0x3C)[0]
    if pe_off + 24 > len(data) or data[pe_off:pe_off + 4] != b"PE\x00\x00":
        return []

    coff_off = pe_off + 4
    num_sections = struct.unpack_from("<H", data, coff_off + 2)[0]
    opt_size = struct.unpack_from("<H", data, coff_off + 16)[0]
    opt_off = coff_off + 20
    magic = struct.unpack_from("<H", data, opt_off)[0]

    # DataDirectory[14] = CLR Runtime Header
    if magic == 0x10B:  # PE32
        dd_off = opt_off + 96
    elif magic == 0x20B:  # PE32+
        dd_off = opt_off + 112
    else:
        return []

    clr_rva, clr_size = struct.unpack_from("<II", data, dd_off + 14 * 8)
    if clr_rva == 0 or clr_size == 0:
        return []

    sec_off = opt_off + opt_size
    sections: List[Tuple[int, int, int, int]] = []
    for i in range(num_sections):
        s = sec_off + i * 40
        vsize, vaddr, raw_size, raw_ptr = struct.unpack_from("<IIII", data, s + 8)
        sections.append((vaddr, vsize, raw_ptr, raw_size))

    clr_off = _rva_to_offset(clr_rva, sections)
    if clr_off is None or clr_off + 16 > len(data):
        return []

    meta_rva, meta_size = struct.unpack_from("<II", data, clr_off + 8)
    meta_off = _rva_to_offset(meta_rva, sections)
    if meta_off is None or data[meta_off:meta_off + 4] != b"BSJB":
        return []

    ver_len = struct.unpack_from("<I", data, meta_off + 12)[0]
    ver_len_padded = (ver_len + 3) & ~3
    streams_hdr_off = meta_off + 16 + ver_len_padded
    num_streams = struct.unpack_from("<H", data, streams_hdr_off + 2)[0]

    pos = streams_hdr_off + 4
    streams: Dict[str, Tuple[int, int]] = {}
    for _ in range(num_streams):
        s_off, s_size = struct.unpack_from("<II", data, pos)
        pos += 8
        name_end = data.find(b"\x00", pos)
        name = data[pos:name_end].decode("ascii", errors="replace")
        pos = (name_end + 1 + 3) & ~3
        streams[name] = (meta_off + s_off, s_size)

    t_stream = streams.get("#~") or streams.get("#-")
    str_stream = streams.get("#Strings")
    if not t_stream or not str_stream:
        return []

    t_off, _ = t_stream
    str_off, str_size = str_stream
    strings_heap = data[str_off:str_off + str_size]

    heap_sizes = data[t_off + 6]
    str_idx_size = 4 if (heap_sizes & 0x01) else 2
    guid_idx_size = 4 if (heap_sizes & 0x02) else 2
    blob_idx_size = 4 if (heap_sizes & 0x04) else 2

    valid_mask, _sorted_mask = struct.unpack_from("<QQ", data, t_off + 8)
    row_counts: Dict[int, int] = {}
    cur = t_off + 24
    for tid in range(64):
        if (valid_mask >> tid) & 1:
            row_counts[tid] = struct.unpack_from("<I", data, cur)[0]
            cur += 4

    def idx_size(table_id: int) -> int:
        return 4 if row_counts.get(table_id, 0) >= 65536 else 2

    def coded_idx_size(tables: Sequence[int], tag_bits: int) -> int:
        max_rows = max((row_counts.get(t, 0) for t in tables), default=0)
        return 4 if max_rows >= (1 << (16 - tag_bits)) else 2

    # Skip table 0x00 (Module) and table 0x01 (TypeRef) to reach 0x02 (TypeDef)
    if 0x00 in row_counts:
        mod_row_sz = 2 + str_idx_size + 3 * guid_idx_size
        cur += row_counts[0x00] * mod_row_sz

    if 0x01 in row_counts:
        # ResolutionScope coded index: Module(0), ModuleRef(1A), AssemblyRef(23), TypeRef(01) -> 2 tag bits
        res_scope_sz = coded_idx_size((0x00, 0x1A, 0x23, 0x01), 2)
        typeref_row_sz = res_scope_sz + 2 * str_idx_size
        cur += row_counts[0x01] * typeref_row_sz

    if 0x02 not in row_counts:
        return []

    # TypeDef: Flags(4) + TypeName(str) + TypeNamespace(str) + Extends(TypeDefOrRef:2bit) + FieldList + MethodList
    extends_sz = coded_idx_size((0x02, 0x01, 0x1B), 2)
    field_idx_sz = idx_size(0x04)
    method_idx_sz = idx_size(0x06)
    typedef_row_sz = 4 + 2 * str_idx_size + extends_sz + field_idx_sz + method_idx_sz

    results: List[Tuple[str, str]] = []
    str_fmt = "<I" if str_idx_size == 4 else "<H"
    for _ in range(row_counts[0x02]):
        name_idx = struct.unpack_from(str_fmt, data, cur + 4)[0]
        ns_idx = struct.unpack_from(str_fmt, data, cur + 4 + str_idx_size)[0]
        cur += typedef_row_sz

        tname = _read_cstr(strings_heap, name_idx)
        tns = _read_cstr(strings_heap, ns_idx)
        if not tname or tname.startswith("<") or tname.startswith("$"):
            continue
        # Strip generic arity suffix (`1, `2)
        if "`" in tname:
            tname = tname.split("`", 1)[0]
        if not tname or not (tname[0].isalpha() or tname[0] == "_"):
            continue
        results.append((tns, tname))

    return results


# =============================================================================
# 2. External Assembly Symbol Catalog (.csproj DLL inspection + fallback)
# =============================================================================

@dataclasses.dataclass(frozen=True)
class ExternalSymbolInfo:
    category: str       # "raft" | "unity" | "fmod" | "modloader" | "steamworks"
    assembly: str       # e.g. "Assembly-CSharp", "UnityEngine.CoreModule", "0Harmony"
    sublayer: str       # e.g. "CoreModule", "PhysicsModule", "Network", "Blocks", ...
    namespace: str
    type_name: str


def classify_raft_sublayer(type_name: str) -> str:
    n = type_name
    if any(k in n for k in ("Network", "Message", "Semih", "Raft_Network", "RGD", "RPC", "Sync")):
        return "Network & Sync"
    if any(k in n for k in ("Save", "Load", "World", "Scene", "GameManager", "Singleton", "ComponentManager", "Helper")):
        return "Lifecycle & Save"
    if any(k in n for k in ("Block", "Quad", "Raft", "Build", "Foundation", "Wall", "Floor", "Pillar", "Sail", "Anchor", "Steering", "MotorWheel", "Engine")):
        return "Block & Raft"
    if any(k in n for k in ("Item", "Inventory", "Slot", "Storage", "Container", "Chest", "Recipe", "Craft", "Equipment", "PlayerInventory", "Pickup")):
        return "Item & Inventory"
    if any(k in n for k in ("Battery", "Pipe", "Tank", "Water", "Fuel", "Biofuel", "Purifier", "Sprinkler", "Cook", "Smelter", "Charger", "Receiver", "Reciever", "Antenna", "Radar")):
        return "Vanilla Machines"
    if any(k in n for k in ("Player", "Character", "Hand", "Tool", "Weapon", "Shark", "Animal", "Plant", "Crop", "Plot", "Weather", "Wind", "Ocean", "Wave", "Island", "Landmark")):
        return "Player & World"
    if any(k in n for k in ("Canvas", "HUD", "UI", "Text", "Display", "Menu", "Tooltip", "Chat", "Localization", "I2")):
        return "Vanilla UI"
    return "Other Raft"


def classify_unity_sublayer(assembly: str, ns: str) -> str:
    if assembly.startswith("UnityEngine."):
        return assembly[len("UnityEngine."):]
    if ns.startswith("UnityEngine."):
        return ns[len("UnityEngine."):].split(".", 1)[0]
    return "CoreModule"


def parse_csproj_references(csproj_path: Path, raft_dir_override: Optional[str] = None) -> List[Tuple[str, Path]]:
    if not csproj_path.exists():
        return []
    try:
        tree = ET.parse(csproj_path)
    except ET.ParseError:
        return []
    root = tree.getroot()

    props: Dict[str, str] = {}
    for pg in root.findall(".//PropertyGroup"):
        for child in pg:
            tag = child.tag.split("}")[-1]
            val = (child.text or "").strip()
            if tag == "RaftDir" and raft_dir_override:
                val = raft_dir_override
            elif tag == "RaftDir" and os.environ.get("RaftDir"):
                val = os.environ["RaftDir"]
            props[tag] = val

    # Expand $(Prop) up to 4 passes
    for _ in range(4):
        for k, v in list(props.items()):
            props[k] = re.sub(r"\$\(([^)]+)\)", lambda m: props.get(m.group(1), m.group(0)), v)

    refs: List[Tuple[str, Path]] = []
    for ref in root.findall(".//Reference"):
        inc = (ref.attrib.get("Include") or "").split(",")[0].strip()
        hp_el = ref.find("HintPath")
        if hp_el is None or not (hp_el.text or "").strip():
            continue
        hp = re.sub(r"\$\(([^)]+)\)", lambda m: props.get(m.group(1), m.group(0)), hp_el.text.strip())
        p = Path(hp)
        if not p.is_absolute():
            p = (csproj_path.parent / p).resolve()
        refs.append((inc, p))
    return refs


# Built-in fallback catalogs when DLLs are unavailable
FALLBACK_UNITY_TYPES: Dict[str, str] = {
    "MonoBehaviour": "CoreModule", "GameObject": "CoreModule", "Transform": "CoreModule",
    "Component": "CoreModule", "Object": "CoreModule", "ScriptableObject": "CoreModule",
    "Vector2": "CoreModule", "Vector3": "CoreModule", "Vector4": "CoreModule",
    "Quaternion": "CoreModule", "Matrix4x4": "CoreModule", "Bounds": "CoreModule",
    "Rect": "CoreModule", "Color": "CoreModule", "Color32": "CoreModule",
    "Mathf": "CoreModule", "Time": "CoreModule", "Debug": "CoreModule",
    "Material": "CoreModule", "Shader": "CoreModule", "Mesh": "CoreModule",
    "MeshFilter": "CoreModule", "MeshRenderer": "CoreModule", "Renderer": "CoreModule",
    "SkinnedMeshRenderer": "CoreModule", "LineRenderer": "CoreModule",
    "MaterialPropertyBlock": "CoreModule", "Texture": "CoreModule", "Texture2D": "CoreModule",
    "Sprite": "CoreModule", "Camera": "CoreModule", "Light": "CoreModule",
    "LayerMask": "CoreModule", "Coroutine": "CoreModule", "WaitForSeconds": "CoreModule",
    "Resources": "CoreModule", "AssetBundle": "CoreModule", "Application": "CoreModule",
    "Screen": "CoreModule", "QualitySettings": "CoreModule", "RenderSettings": "CoreModule",
    "Gizmos": "CoreModule", "PrimitiveType": "CoreModule", "HideFlags": "CoreModule",
    "Collider": "PhysicsModule", "BoxCollider": "PhysicsModule", "SphereCollider": "PhysicsModule",
    "CapsuleCollider": "PhysicsModule", "MeshCollider": "PhysicsModule", "Rigidbody": "PhysicsModule",
    "Physics": "PhysicsModule", "RaycastHit": "PhysicsModule", "Ray": "PhysicsModule",
    "ParticleSystem": "ParticleSystemModule", "Animator": "AnimationModule",
    "Input": "InputLegacyModule", "KeyCode": "InputLegacyModule",
    "GUI": "IMGUIModule", "GUILayout": "IMGUIModule", "GUIStyle": "IMGUIModule",
    "GUIContent": "IMGUIModule", "Event": "IMGUIModule",
    "Canvas": "UI", "RectTransform": "UI", "Image": "UI", "RawImage": "UI",
    "Text": "TextRenderingModule", "Font": "TextRenderingModule",
    "AudioSource": "AudioModule", "AudioClip": "AudioModule", "AudioListener": "AudioModule",
    "ImageConversion": "ImageConversionModule",
}

FALLBACK_MODLOADER_TYPES: Dict[str, str] = {
    "BaseUnityPlugin": "BepInEx", "BepInPlugin": "BepInEx", "BepInDependency": "BepInEx",
    "ManualLogSource": "BepInEx", "ConfigEntry": "BepInEx", "ConfigFile": "BepInEx",
    "Harmony": "0Harmony", "HarmonyPatch": "0Harmony", "HarmonyPrefix": "0Harmony",
    "HarmonyPostfix": "0Harmony", "HarmonyTranspiler": "0Harmony", "HarmonyFinalizer": "0Harmony",
    "AccessTools": "0Harmony", "Traverse": "0Harmony", "CodeInstruction": "0Harmony",
}

FALLBACK_FMOD_TYPES: Dict[str, str] = {
    "RuntimeManager": "FMODUnity", "EventInstance": "FMODUnity", "StudioEventEmitter": "FMODUnity",
    "Channel": "FMODUnity", "ChannelGroup": "FMODUnity", "Sound": "FMODUnity",
    "MODE": "FMODUnity", "RESULT": "FMODUnity", "ATTRIBUTES_3D": "FMODUnity",
    "VECTOR": "FMODUnity", "CREATESOUNDEXINFO": "FMODUnity",
}

FALLBACK_RAFT_TYPES: Set[str] = {
    "Network_Player", "Network_Entity", "Network_Host_Entities", "Raft_Network", "Semih_Network",
    "Raft", "Block", "Block_Foundation", "BlockCreator", "BlockQuad", "SO_BlockQuadType",
    "Item_Base", "ItemManager", "ItemInstance", "ItemInstance_Inventory", "Inventory",
    "PlayerInventory", "Slot", "Storage_Small", "Storage_Medium", "Storage_Large",
    "Battery", "BatteryCharger", "Fuel", "Tank", "Pipe", "WaterPipe", "FuelPipe",
    "Engine", "MotorWheel", "SteeringWheel", "Sail", "Anchor", "Reciever", "Reciever_Antenna",
    "CookingTable", "CookingPot", "Smelter", "Purifier", "Sprinkler", "Cropplot", "Plant",
    "SaveAndLoad", "RGD", "RGD_Block", "RGD_Game", "GameManager", "CanvasHelper",
    "ComponentManager", "SingletonGeneric", "Helper", "Message", "Message_NetworkBehaviour",
    "DisplayTextManager", "NetworkIDManager", "ObjectSpawner", "WorldShiftManager",
    "LocalizationManager", "I2", "PlayerItemManager", "UseItemController",
}

# Common C# / .NET BCL types that must NEVER be misclassified as Raft/Unity
DOTNET_BCL_TYPES: Set[str] = {
    "Object", "String", "Int32", "Int64", "Single", "Double", "Boolean", "Byte", "SByte",
    "Int16", "UInt16", "UInt32", "UInt64", "Char", "Decimal", "Void", "Type", "Enum",
    "Array", "List", "Dictionary", "HashSet", "Queue", "Stack", "LinkedList", "SortedList",
    "SortedDictionary", "SortedSet", "KeyValuePair", "Tuple", "ValueTuple",
    "IEnumerable", "IEnumerator", "ICollection", "IList", "IDictionary", "ISet",
    "IComparable", "IComparer", "IEquatable", "IEqualityComparer", "IDisposable",
    "Action", "Func", "Predicate", "Comparison", "Converter", "EventHandler", "EventArgs",
    "Exception", "SystemException", "ArgumentException", "ArgumentNullException",
    "ArgumentOutOfRangeException", "InvalidOperationException", "NotSupportedException",
    "NotImplementedException", "NullReferenceException", "IndexOutOfRangeException",
    "FormatException", "IOException", "FileNotFoundException",
    "Math", "Random", "Convert", "BitConverter", "Buffer", "Guid", "DateTime", "TimeSpan",
    "StringBuilder", "StringComparison", "StringComparer", "StringSplitOptions", "Encoding",
    "CultureInfo", "NumberStyles", "Regex", "Match", "Group",
    "File", "Directory", "Path", "Stream", "MemoryStream", "FileStream", "StreamReader",
    "StreamWriter", "BinaryReader", "BinaryWriter", "TextReader", "TextWriter",
    "Assembly", "FieldInfo", "PropertyInfo", "MethodInfo", "ConstructorInfo", "MemberInfo",
    "ParameterInfo", "BindingFlags", "Attribute", "Serializable", "NonSerialized",
    "Flags", "Obsolete", "Conditional", "Thread", "Task", "Monitor", "Interlocked",
    "Environment", "GC", "WeakReference", "Nullable", "Console", "Debug", "Trace",
    "Stopwatch", "Process", "Enumerable", "Linq", "Uri", "Version", "IntPtr", "GCHandle",
    "Marshal", "StructLayout", "LayoutKind",
}


class ExternalSymbolIndex:
    """Resolves external type names to (category, assembly, sublayer)."""

    def __init__(self) -> None:
        # type_name -> list of ExternalSymbolInfo (could exist in multiple assemblies, e.g. Object)
        self.by_name: Dict[str, List[ExternalSymbolInfo]] = defaultdict(list)
        self.loaded_assemblies: List[Dict[str, object]] = []
        self.used_dll_metadata: bool = False

    def load_from_csproj(self, csproj_path: Path, raft_dir_override: Optional[str] = None) -> None:
        refs = parse_csproj_references(csproj_path, raft_dir_override)
        for asm_name, dll_path in refs:
            if not dll_path.exists():
                self.loaded_assemblies.append({
                    "assembly": asm_name,
                    "path": str(dll_path),
                    "loaded": False,
                    "types": 0,
                })
                continue

            cat = self._assembly_category(asm_name)
            if not cat:
                continue
            typedefs = extract_dotnet_typedefs(dll_path)
            count = 0
            for ns, tname in typedefs:
                # Filter out compiler-generated or non-game namespaces in Assembly-CSharp (e.g. Steamworks/FMOD if bundled)
                actual_cat = cat
                actual_sub = ""
                if cat == "raft":
                    if ns.startswith("UnityEngine"):
                        actual_cat = "unity"
                        actual_sub = classify_unity_sublayer(asm_name, ns)
                    elif ns.startswith("FMOD"):
                        actual_cat = "fmod"
                        actual_sub = "FMOD"
                    elif ns.startswith("Steamworks"):
                        actual_cat = "steamworks"
                        actual_sub = "Steamworks"
                    elif ns.startswith("System") or ns.startswith("Microsoft"):
                        continue
                    else:
                        actual_sub = classify_raft_sublayer(tname)
                elif cat == "unity":
                    if not ns.startswith("Unity") and ns != "":
                        continue
                    actual_sub = classify_unity_sublayer(asm_name, ns)
                elif cat == "fmod":
                    actual_sub = "FMODUnity" if "FMODUnity" in ns else "FMOD"
                elif cat == "modloader":
                    actual_sub = "0Harmony" if "Harmony" in asm_name else "BepInEx"
                elif cat == "steamworks":
                    actual_sub = "Steamworks"

                self.by_name[tname].append(ExternalSymbolInfo(
                    category=actual_cat,
                    assembly=asm_name,
                    sublayer=actual_sub,
                    namespace=ns,
                    type_name=tname,
                ))
                count += 1

            if count > 0:
                self.used_dll_metadata = True
            self.loaded_assemblies.append({
                "assembly": asm_name,
                "path": str(dll_path),
                "loaded": count > 0,
                "types": count,
            })

        # Always add fallback entries for anything missing
        self._load_fallbacks()

    def _load_fallbacks(self) -> None:
        for t, sub in FALLBACK_UNITY_TYPES.items():
            if not any(i.category == "unity" for i in self.by_name.get(t, [])):
                self.by_name[t].append(ExternalSymbolInfo("unity", f"UnityEngine.{sub}", sub, "UnityEngine", t))
        for t, sub in FALLBACK_MODLOADER_TYPES.items():
            if not any(i.category == "modloader" for i in self.by_name.get(t, [])):
                self.by_name[t].append(ExternalSymbolInfo("modloader", sub, sub, sub, t))
        for t, sub in FALLBACK_FMOD_TYPES.items():
            if not any(i.category == "fmod" for i in self.by_name.get(t, [])):
                self.by_name[t].append(ExternalSymbolInfo("fmod", "FMODUnity", sub, "FMODUnity", t))
        for t in FALLBACK_RAFT_TYPES:
            if not any(i.category == "raft" for i in self.by_name.get(t, [])):
                self.by_name[t].append(ExternalSymbolInfo("raft", "Assembly-CSharp", classify_raft_sublayer(t), "", t))

    @staticmethod
    def _assembly_category(asm_name: str) -> Optional[str]:
        low = asm_name.lower()
        if low == "assembly-csharp":
            return "raft"
        if low.startswith("unityengine"):
            return "unity"
        if "fmod" in low:
            return "fmod"
        if "bepinex" in low or "harmony" in low:
            return "modloader"
        if "steamworks" in low:
            return "steamworks"
        return None

    def resolve(
        self,
        ident: str,
        file_usings: Set[str],
        qualifier: Optional[str] = None,
    ) -> Optional[ExternalSymbolInfo]:
        # Handle explicit namespace qualification (e.g. UnityEngine.Object, FMOD.Channel, HarmonyLib.AccessTools)
        if qualifier:
            if qualifier.startswith("UnityEngine"):
                cands = [c for c in self.by_name.get(ident, []) if c.category == "unity"]
                if cands:
                    return cands[0]
                return ExternalSymbolInfo("unity", qualifier, classify_unity_sublayer(qualifier, qualifier), qualifier, ident)
            if qualifier.startswith("FMOD"):
                return ExternalSymbolInfo("fmod", "FMODUnity", qualifier.split(".")[0], qualifier, ident)
            if qualifier.startswith("HarmonyLib"):
                return ExternalSymbolInfo("modloader", "0Harmony", "0Harmony", "HarmonyLib", ident)
            if qualifier.startswith("BepInEx"):
                return ExternalSymbolInfo("modloader", "BepInEx", "BepInEx", qualifier, ident)
            if qualifier.startswith("Steamworks"):
                return ExternalSymbolInfo("steamworks", "com.rlabrecque.steamworks.net", "Steamworks", "Steamworks", ident)
            if qualifier.startswith("System"):
                return None

        cands = self.by_name.get(ident)
        if not cands:
            return None

        # Avoid misclassifying common .NET BCL types (Object, Debug, Random, Event, etc.) unless UnityEngine is imported and appropriate
        if ident in DOTNET_BCL_TYPES:
            # Special case: UnityEngine.Debug, UnityEngine.Random, UnityEngine.Object, UnityEngine.Event
            if ident in ("Debug", "Random", "Event", "Object") and any(u.startswith("UnityEngine") for u in file_usings):
                u_cands = [c for c in cands if c.category == "unity"]
                if u_cands and ident != "Object":
                    return u_cands[0]
            return None

        # Prefer candidate whose namespace is explicitly in file_usings
        for c in cands:
            if c.namespace and c.namespace in file_usings:
                return c

        # Unity types only match if file has a UnityEngine using
        has_unity_using = any(u.startswith("UnityEngine") for u in file_usings)
        has_fmod_using = any(u.startswith("FMOD") for u in file_usings)
        has_harmony_using = any(u.startswith("HarmonyLib") or u.startswith("BepInEx") for u in file_usings)
        has_steam_using = any(u.startswith("Steamworks") for u in file_usings)

        for c in cands:
            if c.category == "unity" and has_unity_using:
                return c
            if c.category == "modloader" and has_harmony_using:
                return c
            if c.category == "fmod" and has_fmod_using:
                return c
            if c.category == "steamworks" and has_steam_using:
                return c

        # Raft Assembly-CSharp types live in global namespace ("") so any file can reference them directly!
        # Guard against short/lowercase/ambiguous names (require UpperCase start & length >= 3)
        if len(ident) >= 3 and ident[0].isupper():
            for c in cands:
                if c.category == "raft" and (c.namespace == "" or c.namespace in file_usings):
                    return c

        return None


# =============================================================================
# 3. C# Source Code Tokenizer & Dependency Analyzer
# =============================================================================

DEFAULT_EXCLUDE_DIRS = {
    ".git", ".vs", ".vscode", ".idea", "bin", "obj", "build", "dist", "out",
    "libs", "node_modules", "__pycache__",
}

CS_KEYWORDS = {
    "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char",
    "checked", "class", "const", "continue", "decimal", "default", "delegate",
    "do", "double", "else", "enum", "event", "explicit", "extern", "false",
    "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit",
    "in", "int", "interface", "internal", "is", "lock", "long", "namespace",
    "new", "null", "object", "operator", "out", "override", "params", "private",
    "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
    "short", "sizeof", "stackalloc", "static", "string", "struct", "switch",
    "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
    "unsafe", "ushort", "using", "var", "virtual", "void", "volatile", "while",
    "async", "await", "nameof", "yield", "where", "partial", "get", "set",
    "add", "remove", "value", "global",
}

TOKEN_RE = re.compile(
    r"""
    (?P<COMMENT_BLOCK>/\*[\s\S]*?\*/)
    |(?P<COMMENT_LINE>//[^\n]*)
    |(?P<PREPROC>^\s*\#[^\n]*)
    |(?P<VERBATIM_STR>(?:\$@|@\$|@)"(?:""|[^"])*")
    |(?P<STRING>\$?"(?:\\.|[^"\\])*")
    |(?P<CHAR>'(?:\\.|[^'\\])*')
    |(?P<NUMBER>\b0[xX][0-9a-fA-F_]+[uUlL]*\b|\b\d[\d_]*(?:\.[\d_]+)?(?:[eE][+-]?\d+)?[fFdDmMuUlL]*\b)
    |(?P<IDENT>@?[A-Za-z_][A-Za-z0-9_]*)
    |(?P<OP>=>|\?\?=|\?\?|\?\.|==|!=|<=|>=|&&|\|\||\+\+|--|\+=|-=|\*=|/=|%=|&=|\|=|\^=|<<=|>>=|<<|>>|::)
    |(?P<PUNCT>[{}\[\]().,;:\+\-\*/%&|\^!~<>=?])
    |(?P<NEWLINE>\n)
    |(?P<WS>[ \t\r]+)
    |(?P<OTHER>.)
    """,
    re.VERBOSE | re.MULTILINE,
)


@dataclasses.dataclass(frozen=True)
class Token:
    kind: str   # KEYWORD, IDENT, STRING, NUMBER, OP, PUNCT
    value: str
    line: int


def tokenize_cs(source: str) -> Tuple[List[Token], int]:
    """Tokenize C# source, stripping comments/whitespace, returning (tokens, code_lines)."""
    tokens: List[Token] = []
    line = 1
    code_lines: Set[int] = set()
    for m in TOKEN_RE.finditer(source):
        kind = m.lastgroup
        val = m.group(0)
        if kind == "NEWLINE":
            line += 1
            continue
        if kind in ("WS", "COMMENT_LINE", "PREPROC"):
            continue
        if kind == "COMMENT_BLOCK":
            line += val.count("\n")
            continue
        if kind in ("VERBATIM_STR", "STRING"):
            tokens.append(Token("STRING", val, line))
            code_lines.add(line)
            line += val.count("\n")
            continue
        if kind == "CHAR":
            tokens.append(Token("CHAR", val, line))
            code_lines.add(line)
            continue
        if kind == "IDENT":
            raw = val[1:] if val.startswith("@") else val
            tk = "KEYWORD" if (not val.startswith("@") and raw in CS_KEYWORDS) else "IDENT"
            tokens.append(Token(tk, raw, line))
            code_lines.add(line)
            continue
        if kind in ("NUMBER", "OP", "PUNCT"):
            tokens.append(Token(kind, val, line))
            code_lines.add(line)
            continue
    return tokens, len(code_lines)


@dataclasses.dataclass
class TypeDecl:
    name: str
    kind: str           # class | struct | interface | enum | delegate
    namespace: str
    file_rel: str
    line: int
    is_partial: bool
    bases: List[str]    # raw base type identifiers


@dataclasses.dataclass
class FileInfo:
    rel_path: str
    module: str         # top-level dir under src/IndustrialRaft (e.g. "Systems", "Machines", "Compat")
    submodule: str      # up to 2 levels (e.g. "Systems/Power", "Machines/Processors", "Compat")
    loc: int
    namespaces: List[str]
    usings: Set[str]
    using_aliases: Dict[str, str]
    declared_types: List[TypeDecl]
    tokens: List[Token]
    raw_source: str


def derive_module_paths(rel_path: str) -> Tuple[str, str]:
    parts = rel_path.replace("\\", "/").split("/")
    if len(parts) == 1:
        return "Root", "Root"
    mod = parts[0]
    if len(parts) >= 3:
        sub = f"{parts[0]}/{parts[1]}"
    else:
        sub = parts[0]
    return mod, sub


def parse_file_declarations(rel_path: str, raw_source: str) -> FileInfo:
    tokens, loc = tokenize_cs(raw_source)
    mod, sub = derive_module_paths(rel_path)

    usings: Set[str] = set()
    using_aliases: Dict[str, str] = {}
    namespaces: List[str] = []
    declared_types: List[TypeDecl] = []

    n = len(tokens)
    i = 0
    current_ns = ""

    while i < n:
        tk = tokens[i]

        # using Foo.Bar; or using Alias = Foo.Bar;
        if tk.kind == "KEYWORD" and tk.value == "using":
            # skip `using (` statement
            if i + 1 < n and tokens[i + 1].value == "(":
                i += 1
                continue
            j = i + 1
            if j < n and tokens[j].kind == "KEYWORD" and tokens[j].value == "static":
                j += 1
            parts: List[str] = []
            alias: Optional[str] = None
            while j < n and tokens[j].value != ";":
                if tokens[j].value == "=":
                    alias = "".join(parts)
                    parts = []
                elif tokens[j].kind == "IDENT" or tokens[j].value == ".":
                    parts.append(tokens[j].value)
                j += 1
            target = "".join(parts)
            if target:
                if alias:
                    using_aliases[alias] = target
                else:
                    usings.add(target)
            i = j + 1
            continue

        # namespace Foo.Bar
        if tk.kind == "KEYWORD" and tk.value == "namespace":
            j = i + 1
            parts = []
            while j < n and tokens[j].value not in ("{", ";"):
                if tokens[j].kind == "IDENT" or tokens[j].value == ".":
                    parts.append(tokens[j].value)
                j += 1
            ns = "".join(parts)
            if ns:
                current_ns = ns
                if ns not in namespaces:
                    namespaces.append(ns)
            i = j + 1
            continue

        # class / struct / interface / enum
        if tk.kind == "KEYWORD" and tk.value in ("class", "struct", "interface", "enum"):
            # Make sure it's not a generic constraint `where T : class` or `where T : struct`
            if i > 0 and tokens[i - 1].value in (":", ","):
                i += 1
                continue
            if i + 1 < n and tokens[i + 1].kind == "IDENT":
                tname = tokens[i + 1].value
                is_partial = (i > 0 and tokens[i - 1].kind == "KEYWORD" and tokens[i - 1].value == "partial")
                # Parse base list up to '{' or 'where'
                j = i + 2
                # Skip generic type params <T, U>
                if j < n and tokens[j].value == "<":
                    depth = 1
                    j += 1
                    while j < n and depth > 0:
                        if tokens[j].value == "<":
                            depth += 1
                        elif tokens[j].value == ">":
                            depth -= 1
                        j += 1
                bases: List[str] = []
                if j < n and tokens[j].value == ":":
                    j += 1
                    # Collect base types until '{' or 'where'
                    angle = 0
                    cur_base: List[str] = []
                    while j < n and tokens[j].value != "{" and not (tokens[j].kind == "KEYWORD" and tokens[j].value == "where"):
                        tv = tokens[j].value
                        if tv == "<":
                            angle += 1
                        elif tv == ">":
                            angle = max(0, angle - 1)
                        elif tv == "," and angle == 0:
                            if cur_base:
                                bases.append(cur_base[-1])
                                cur_base = []
                        elif angle == 0 and tokens[j].kind == "IDENT":
                            cur_base.append(tv)
                        j += 1
                    if cur_base:
                        bases.append(cur_base[-1])
                declared_types.append(TypeDecl(
                    name=tname,
                    kind=tk.value,
                    namespace=current_ns,
                    file_rel=rel_path,
                    line=tk.line,
                    is_partial=is_partial,
                    bases=bases,
                ))
                i = i + 2
                continue

        i += 1

    return FileInfo(
        rel_path=rel_path,
        module=mod,
        submodule=sub,
        loc=loc,
        namespaces=namespaces,
        usings=usings,
        using_aliases=using_aliases,
        declared_types=declared_types,
        tokens=tokens,
        raw_source=raw_source,
    )


HARMONY_PATCH_RE = re.compile(
    r'\[HarmonyPatch\s*\(\s*typeof\s*\(\s*([A-Za-z0-9_.]+)\s*\)\s*(?:,\s*(?:"([^"]+)"|nameof\s*\(\s*([A-Za-z0-9_.]+)\s*\)))?',
    re.MULTILINE,
)

REFLECTION_RE = re.compile(
    r'(?:AccessTools\.(?:Field|Property|Method|TypeByName|Constructor)\s*\(\s*(?:typeof\s*\(\s*([A-Za-z0-9_.]+)\s*\)|"([^"]+)")\s*(?:,\s*"([^"]+)")?|typeof\s*\(\s*([A-Za-z0-9_.]+)\s*\)\s*\.\s*Get(?:Field|Property|Method)\s*\(\s*"([^"]+)")',
    re.MULTILINE,
)


def extract_harmony_and_reflection(fi: FileInfo) -> Tuple[List[Dict[str, object]], List[Dict[str, object]]]:
    patches: List[Dict[str, object]] = []
    reflections: List[Dict[str, object]] = []
    src = fi.raw_source

    for m in HARMONY_PATCH_RE.finditer(src):
        target_type = m.group(1).split(".")[-1]
        method = m.group(2) or (m.group(3).split(".")[-1] if m.group(3) else "")
        line = src.count("\n", 0, m.start()) + 1
        patches.append({
            "file": fi.rel_path,
            "target_type": target_type,
            "target_method": method or "(class-level)",
            "line": line,
        })

    for m in REFLECTION_RE.finditer(src):
        target_type = (m.group(1) or m.group(2) or m.group(4) or "").split(".")[-1]
        member = m.group(3) or m.group(5) or ""
        if not target_type:
            continue
        line = src.count("\n", 0, m.start()) + 1
        reflections.append({
            "file": fi.rel_path,
            "target_type": target_type,
            "member": member,
            "line": line,
        })

    return patches, reflections


def tarjan_scc(nodes: Iterable[str], adj: Dict[str, Set[str]]) -> List[List[str]]:
    """Tarjan's strongly connected components algorithm for cycle detection."""
    index = 0
    stack: List[str] = []
    on_stack: Set[str] = set()
    indices: Dict[str, int] = {}
    lowlink: Dict[str, int] = {}
    sccs: List[List[str]] = []

    sys.setrecursionlimit(max(sys.getrecursionlimit(), 10000))

    def strongconnect(v: str) -> None:
        nonlocal index
        indices[v] = index
        lowlink[v] = index
        index += 1
        stack.append(v)
        on_stack.add(v)

        for w in adj.get(v, ()):
            if w not in indices:
                strongconnect(w)
                lowlink[v] = min(lowlink[v], lowlink[w])
            elif w in on_stack:
                lowlink[v] = min(lowlink[v], indices[w])

        if lowlink[v] == indices[v]:
            comp: List[str] = []
            while True:
                w = stack.pop()
                on_stack.remove(w)
                comp.append(w)
                if w == v:
                    break
            if len(comp) > 1:
                sccs.append(sorted(comp))

    for v in sorted(set(nodes)):
        if v not in indices:
            strongconnect(v)
    return sccs


def analyze_project(
    src_dir: Path,
    csproj_path: Path,
    raft_dir_override: Optional[str] = None,
    use_dll: bool = True,
) -> Dict[str, object]:
    # 1. Build External Symbol Index
    ext_index = ExternalSymbolIndex()
    if use_dll:
        ext_index.load_from_csproj(csproj_path, raft_dir_override)
    else:
        ext_index._load_fallbacks()

    # 2. Scan all .cs files
    cs_files: List[Path] = []
    for root, dirs, files in os.walk(src_dir):
        dirs[:] = [d for d in dirs if d not in DEFAULT_EXCLUDE_DIRS]
        for fn in sorted(files):
            if fn.endswith(".cs"):
                cs_files.append(Path(root) / fn)

    file_infos: Dict[str, FileInfo] = {}
    # type_name -> list of file_rel (partial classes may span multiple files)
    internal_type_to_files: Dict[str, List[str]] = defaultdict(list)
    internal_namespaces: Set[str] = set()

    for p in cs_files:
        rel = p.relative_to(src_dir).as_posix()
        try:
            text = p.read_text(encoding="utf-8-sig", errors="replace")
        except OSError:
            continue
        fi = parse_file_declarations(rel, text)
        file_infos[rel] = fi
        for ns in fi.namespaces:
            internal_namespaces.add(ns)
        for td in fi.declared_types:
            if rel not in internal_type_to_files[td.name]:
                internal_type_to_files[td.name].append(rel)

    # 3. Pass 2: Resolve dependencies per file
    # Internal edges: (src_file, dst_file) -> {count, kinds, symbols, lines}
    internal_edges: Dict[Tuple[str, str], Dict[str, object]] = {}
    # External edges: (src_file, category, sublayer, type_name) -> {count, lines, assembly}
    external_refs: Dict[Tuple[str, str, str, str], Dict[str, object]] = {}
    all_harmony_patches: List[Dict[str, object]] = []
    all_reflections: List[Dict[str, object]] = []

    known_ns_roots = {
        "UnityEngine", "FMOD", "FMODUnity", "HarmonyLib", "BepInEx", "Steamworks", "System", "IndustrialRaft",
    }

    def add_internal_edge(src_f: str, dst_f: str, sym: str, kind: str, line: int) -> None:
        if src_f == dst_f:
            return
        key = (src_f, dst_f)
        rec = internal_edges.get(key)
        if rec is None:
            rec = {"count": 0, "kinds": set(), "symbols": Counter(), "lines": []}
            internal_edges[key] = rec
        rec["count"] += 1
        rec["kinds"].add(kind)
        rec["symbols"][sym] += 1
        if len(rec["lines"]) < 12 and line not in rec["lines"]:
            rec["lines"].append(line)

    def add_external_ref(src_f: str, info: ExternalSymbolInfo, line: int) -> None:
        key = (src_f, info.category, info.sublayer, info.type_name)
        rec = external_refs.get(key)
        if rec is None:
            rec = {"count": 0, "lines": [], "assembly": info.assembly, "namespace": info.namespace}
            external_refs[key] = rec
        rec["count"] += 1
        if len(rec["lines"]) < 12 and line not in rec["lines"]:
            rec["lines"].append(line)

    for rel, fi in file_infos.items():
        h_patches, refls = extract_harmony_and_reflection(fi)
        all_harmony_patches.extend(h_patches)
        all_reflections.extend(refls)

        # Record Harmony patch target types as Raft dependencies if applicable
        for hp in h_patches:
            tt = str(hp["target_type"])
            if tt in internal_type_to_files:
                for dst_f in internal_type_to_files[tt]:
                    add_internal_edge(rel, dst_f, tt, "patch", int(hp["line"]))
            else:
                einfo = ext_index.resolve(tt, fi.usings)
                if einfo:
                    add_external_ref(rel, einfo, int(hp["line"]))

        # Record inheritance / interface implementation edges explicitly
        local_declared_names = {td.name for td in fi.declared_types}
        for td in fi.declared_types:
            for base in td.bases:
                if base in internal_type_to_files:
                    for dst_f in internal_type_to_files[base]:
                        add_internal_edge(rel, dst_f, base, "inherits", td.line)
                else:
                    einfo = ext_index.resolve(base, fi.usings)
                    if einfo:
                        add_external_ref(rel, einfo, td.line)

        # Scan tokens for type usages
        toks = fi.tokens
        tn = len(toks)
        in_using_or_ns = False
        bracket_depth = 0

        for idx, tk in enumerate(toks):
            if tk.kind == "KEYWORD" and tk.value in ("using", "namespace"):
                if idx + 1 < tn and toks[idx + 1].value != "(":
                    in_using_or_ns = True
                continue
            if in_using_or_ns:
                if tk.value in (";", "{"):
                    in_using_or_ns = False
                continue

            if tk.value == "[":
                bracket_depth += 1
                continue
            if tk.value == "]":
                bracket_depth = max(0, bracket_depth - 1)
                continue

            if tk.kind != "IDENT":
                continue

            ident = tk.value
            # Resolve using alias (e.g. `using UObj = UnityEngine.Object;`)
            alias_target = fi.using_aliases.get(ident)
            qualifier: Optional[str] = None
            if alias_target:
                parts = alias_target.split(".")
                if len(parts) > 1:
                    qualifier = ".".join(parts[:-1])
                    ident = parts[-1]
                else:
                    ident = alias_target

            prev_tk = toks[idx - 1] if idx > 0 else None
            next_tk = toks[idx + 1] if idx + 1 < tn else None

            # Skip type declaration header name itself
            if prev_tk and prev_tk.kind == "KEYWORD" and prev_tk.value in ("class", "struct", "interface", "enum"):
                continue

            # If preceded by '.', check whether it's a namespace-qualified type or a member access
            if prev_tk and prev_tk.value == ".":
                # Walk backward to collect dotted qualifier chain
                q_parts: List[str] = []
                k = idx - 2
                while k >= 0 and toks[k].kind == "IDENT":
                    q_parts.append(toks[k].value)
                    if k - 1 >= 0 and toks[k - 1].value == ".":
                        k -= 2
                    else:
                        break
                q_parts.reverse()
                if q_parts and q_parts[0] in known_ns_roots:
                    qualifier = ".".join(q_parts)
                else:
                    # Regular member access `obj.Prop` -> skip unless it's a known nested/qualified type after IndustrialRaft
                    continue

            # If followed by '(' -> likely a method call UNLESS preceded by 'new', inside attribute '[...]', or cast
            is_attr = bracket_depth > 0
            if next_tk and next_tk.value == "(":
                if not (is_attr or (prev_tk and prev_tk.kind == "KEYWORD" and prev_tk.value == "new")):
                    continue

            # Check internal types first (unless explicitly qualified to external namespace)
            if (not qualifier or qualifier.startswith("IndustrialRaft")) and ident in internal_type_to_files:
                # Avoid false match if it's a lowercase identifier or same-file non-partial type
                dst_files = internal_type_to_files[ident]
                for dst_f in dst_files:
                    if dst_f != rel:
                        add_internal_edge(rel, dst_f, ident, "uses", tk.line)
                continue

            # Resolve external type (Raft / Unity / FMOD / BepInEx / Harmony / Steamworks)
            einfo = ext_index.resolve(ident, fi.usings, qualifier)
            if einfo is None and is_attr and not ident.endswith("Attribute"):
                einfo = ext_index.resolve(ident + "Attribute", fi.usings, qualifier)
            if einfo is not None:
                add_external_ref(rel, einfo, tk.line)

    # 4. Aggregate File Metrics, Module Metrics, External Hotspots, and SCC Cycles
    file_fan_out: Dict[str, Set[str]] = defaultdict(set)
    file_fan_in: Dict[str, Set[str]] = defaultdict(set)
    mod_edges: Dict[Tuple[str, str], Dict[str, object]] = {}
    submod_edges: Dict[Tuple[str, str], Dict[str, object]] = {}

    for (src_f, dst_f), rec in internal_edges.items():
        file_fan_out[src_f].add(dst_f)
        file_fan_in[dst_f].add(src_f)

        sm, dm = file_infos[src_f].module, file_infos[dst_f].module
        if sm != dm:
            me = mod_edges.setdefault((sm, dm), {"count": 0, "file_pairs": 0, "kinds": set()})
            me["count"] += rec["count"]
            me["file_pairs"] += 1
            me["kinds"].update(rec["kinds"])

        ss, ds = file_infos[src_f].submodule, file_infos[dst_f].submodule
        if ss != ds:
            se = submod_edges.setdefault((ss, ds), {"count": 0, "file_pairs": 0, "kinds": set()})
            se["count"] += rec["count"]
            se["file_pairs"] += 1
            se["kinds"].update(rec["kinds"])

    # External stats per file & global hotspots
    file_ext: Dict[str, Dict[str, List[Dict[str, object]]]] = defaultdict(lambda: defaultdict(list))
    ext_type_usage: Dict[Tuple[str, str, str], Dict[str, object]] = {}

    for (src_f, cat, sub, tname), rec in external_refs.items():
        file_ext[src_f][cat].append({
            "type": tname,
            "sublayer": sub,
            "assembly": rec["assembly"],
            "count": rec["count"],
            "lines": rec["lines"],
        })
        ek = (cat, sub, tname)
        eu = ext_type_usage.get(ek)
        if eu is None:
            eu = {"category": cat, "sublayer": sub, "type": tname, "assembly": rec["assembly"], "files": [], "total_refs": 0}
            ext_type_usage[ek] = eu
        eu["files"].append({"file": src_f, "module": file_infos[src_f].module, "count": rec["count"], "lines": rec["lines"]})
        eu["total_refs"] += rec["count"]

    # Detect cycles (SCCs)
    file_sccs = tarjan_scc(file_infos.keys(), file_fan_out)
    mod_adj: Dict[str, Set[str]] = defaultdict(set)
    for sm, dm in mod_edges:
        mod_adj[sm].add(dm)
    mod_sccs = tarjan_scc({fi.module for fi in file_infos.values()}, mod_adj)

    submod_adj: Dict[str, Set[str]] = defaultdict(set)
    for ss, ds in submod_edges:
        submod_adj[ss].add(ds)
    submod_sccs = tarjan_scc({fi.submodule for fi in file_infos.values()}, submod_adj)

    # Build serializable data payload
    files_payload: List[Dict[str, object]] = []
    for rel, fi in sorted(file_infos.items()):
        fi_out = len(file_fan_out[rel])
        fi_in = len(file_fan_in[rel])
        instability = round(fi_out / (fi_in + fi_out), 3) if (fi_in + fi_out) > 0 else 0.0
        ext_map = file_ext.get(rel, {})
        raft_list = sorted(ext_map.get("raft", []), key=lambda x: (-x["count"], x["type"]))
        unity_list = sorted(ext_map.get("unity", []), key=lambda x: (-x["count"], x["type"]))
        fmod_list = sorted(ext_map.get("fmod", []), key=lambda x: (-x["count"], x["type"]))
        mod_list = sorted(ext_map.get("modloader", []), key=lambda x: (-x["count"], x["type"]))
        steam_list = sorted(ext_map.get("steamworks", []), key=lambda x: (-x["count"], x["type"]))

        is_pure = (len(raft_list) == 0 and len(unity_list) == 0 and len(fmod_list) == 0 and len(mod_list) == 0 and len(steam_list) == 0)
        is_monobehaviour = any(
            any(b in ("MonoBehaviour", "BaseUnityPlugin", "Network_Behaviour", "Block") for b in td.bases)
            for td in fi.declared_types
        )

        files_payload.append({
            "id": rel,
            "name": Path(rel).name,
            "module": fi.module,
            "submodule": fi.submodule,
            "loc": fi.loc,
            "types": [{"name": td.name, "kind": td.kind, "partial": td.is_partial, "bases": td.bases} for td in fi.declared_types],
            "fan_in": fi_in,
            "fan_out": fi_out,
            "instability": instability,
            "is_pure": is_pure,
            "is_monobehaviour": is_monobehaviour,
            "raft_types": raft_list,
            "unity_types": unity_list,
            "fmod_types": fmod_list,
            "modloader_types": mod_list,
            "steamworks_types": steam_list,
        })

    # Module & Submodule rollups
    submodules_map: Dict[str, Dict[str, object]] = {}
    for fp in files_payload:
        sub = str(fp["submodule"])
        sm = submodules_map.setdefault(sub, {
            "id": sub,
            "module": fp["module"],
            "file_count": 0,
            "loc": 0,
            "pure_count": 0,
            "raft_types": set(),
            "unity_types": set(),
            "unity_sublayers": Counter(),
            "raft_sublayers": Counter(),
            "fmod_refs": 0,
            "modloader_refs": 0,
        })
        sm["file_count"] += 1
        sm["loc"] += fp["loc"]
        if fp["is_pure"]:
            sm["pure_count"] += 1
        for x in fp["raft_types"]:
            sm["raft_types"].add(x["type"])
            sm["raft_sublayers"][x["sublayer"]] += x["count"]
        for x in fp["unity_types"]:
            sm["unity_types"].add(x["type"])
            sm["unity_sublayers"][x["sublayer"]] += x["count"]
        sm["fmod_refs"] += sum(x["count"] for x in fp["fmod_types"])
        sm["modloader_refs"] += sum(x["count"] for x in fp["modloader_types"])

    submodules_payload = []
    for sub, sm in sorted(submodules_map.items()):
        submodules_payload.append({
            "id": sub,
            "module": sm["module"],
            "file_count": sm["file_count"],
            "loc": sm["loc"],
            "pure_count": sm["pure_count"],
            "raft_type_count": len(sm["raft_types"]),
            "unity_type_count": len(sm["unity_types"]),
            "raft_sublayers": dict(sm["raft_sublayers"]),
            "unity_sublayers": dict(sm["unity_sublayers"]),
            "fmod_refs": sm["fmod_refs"],
            "modloader_refs": sm["modloader_refs"],
        })

    file_edges_payload = [
        {
            "source": s,
            "target": d,
            "count": r["count"],
            "kinds": sorted(r["kinds"]),
            "symbols": [k for k, _ in r["symbols"].most_common(8)],
            "lines": r["lines"],
        }
        for (s, d), r in sorted(internal_edges.items())
    ]

    mod_edges_payload = [
        {
            "source": s,
            "target": d,
            "count": r["count"],
            "file_pairs": r["file_pairs"],
            "kinds": sorted(r["kinds"]),
        }
        for (s, d), r in sorted(mod_edges.items())
    ]

    submod_edges_payload = [
        {
            "source": s,
            "target": d,
            "count": r["count"],
            "file_pairs": r["file_pairs"],
            "kinds": sorted(r["kinds"]),
        }
        for (s, d), r in sorted(submod_edges.items())
    ]

    ext_hotspots = sorted(
        ext_type_usage.values(),
        key=lambda x: (-len(x["files"]), -x["total_refs"], x["type"]),
    )
    for eh in ext_hotspots:
        eh["files"] = sorted(eh["files"], key=lambda f: (-f["count"], f["file"]))

    # Boundary violations: non-Compat / non-Patches files with heavy direct Raft coupling (>= 3 distinct Raft types)
    raft_leak_files = [
        {
            "file": fp["id"],
            "module": fp["module"],
            "raft_type_count": len(fp["raft_types"]),
            "raft_types": [x["type"] for x in fp["raft_types"][:10]],
        }
        for fp in files_payload
        if fp["module"] not in ("Compat", "Patches") and len(fp["raft_types"]) >= 3
    ]
    raft_leak_files.sort(key=lambda x: (-x["raft_type_count"], x["file"]))

    summary = {
        "generated_at": datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "src_dir": str(src_dir),
        "dll_metadata_loaded": ext_index.used_dll_metadata,
        "loaded_assemblies": ext_index.loaded_assemblies,
        "total_files": len(files_payload),
        "total_loc": sum(fp["loc"] for fp in files_payload),
        "total_types": sum(len(fp["types"]) for fp in files_payload),
        "total_modules": len({fp["module"] for fp in files_payload}),
        "total_submodules": len(submodules_payload),
        "total_internal_edges": len(file_edges_payload),
        "pure_csharp_files": sum(1 for fp in files_payload if fp["is_pure"]),
        "raft_unique_types": sum(1 for e in ext_hotspots if e["category"] == "raft"),
        "unity_unique_types": sum(1 for e in ext_hotspots if e["category"] == "unity"),
        "harmony_patch_count": len(all_harmony_patches),
        "reflection_site_count": len(all_reflections),
        "module_cycle_count": len(mod_sccs),
        "submodule_cycle_count": len(submod_sccs),
        "file_cycle_count": len(file_sccs),
    }

    return {
        "summary": summary,
        "files": files_payload,
        "submodules": submodules_payload,
        "file_edges": file_edges_payload,
        "module_edges": mod_edges_payload,
        "submodule_edges": submod_edges_payload,
        "external_hotspots": ext_hotspots,
        "harmony_patches": all_harmony_patches,
        "reflections": all_reflections,
        "cycles": {
            "modules": mod_sccs,
            "submodules": submod_sccs,
            "files": file_sccs,
        },
        "raft_leak_files": raft_leak_files,
    }


# =============================================================================
# 4. Self-Contained Interactive HTML Visualization Generator
# =============================================================================

HTML_TEMPLATE = r"""<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<meta name="viewport" content="width=device-width, initial-scale=1.0" />
<title>Industrial Raft 依赖可视化分析报告</title>
<style>
  :root {
    --bg: #0b1120;
    --panel: #111827;
    --panel2: #1e293b;
    --border: #334155;
    --text: #e2e8f0;
    --muted: #94a3b8;
    --blue: #60a5fa;
    --purple: #c084fc;
    --orange: #fb923c;
    --green: #4ade80;
    --amber: #facc15;
    --red: #f87171;
    --cyan: #22d3ee;
  }
  * { box-sizing: border-box; margin: 0; padding: 0; }
  body {
    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", "PingFang SC", "Microsoft YaHei", sans-serif;
    background: var(--bg);
    color: var(--text);
    height: 100vh;
    display: flex;
    flex-direction: column;
    overflow: hidden;
    font-size: 13px;
  }
  header {
    background: var(--panel);
    border-bottom: 1px solid var(--border);
    padding: 10px 18px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    flex-shrink: 0;
  }
  .brand { display: flex; align-items: center; gap: 10px; }
  .brand h1 { font-size: 16px; font-weight: 700; letter-spacing: 0.3px; }
  .badge {
    font-size: 11px; padding: 2px 8px; border-radius: 999px;
    background: rgba(96, 165, 250, 0.15); color: var(--blue); border: 1px solid rgba(96, 165, 250, 0.35);
  }
  .badge.green { background: rgba(74, 222, 128, 0.14); color: var(--green); border-color: rgba(74, 222, 128, 0.35); }
  .badge.orange { background: rgba(251, 146, 60, 0.14); color: var(--orange); border-color: rgba(251, 146, 60, 0.35); }
  .badge.red { background: rgba(248, 113, 113, 0.14); color: var(--red); border-color: rgba(248, 113, 113, 0.35); }
  .badge.amber { background: rgba(250, 204, 21, 0.14); color: var(--amber); border-color: rgba(250, 204, 21, 0.35); }
  .tabs { display: flex; gap: 6px; }
  .tab-btn {
    background: transparent; color: var(--muted); border: 1px solid transparent;
    padding: 6px 12px; border-radius: 6px; cursor: pointer; font-size: 13px; font-weight: 500;
    transition: all 0.15s;
  }
  .tab-btn:hover { color: var(--text); background: var(--panel2); }
  .tab-btn.active { color: #fff; background: #2563eb; border-color: #3b82f6; }

  .kpi-bar {
    display: flex; gap: 10px; padding: 8px 18px; background: #0f172a;
    border-bottom: 1px solid var(--border); overflow-x: auto; flex-shrink: 0;
  }
  .kpi {
    background: var(--panel); border: 1px solid var(--border); border-radius: 8px;
    padding: 6px 12px; min-width: 112px;
  }
  .kpi .val { font-size: 17px; font-weight: 700; line-height: 1.2; }
  .kpi .lbl { font-size: 11px; color: var(--muted); margin-top: 2px; }

  main { flex: 1; display: flex; overflow: hidden; position: relative; }
  .view { display: none; flex: 1; overflow: hidden; }
  .view.active { display: flex; }

  /* Graph View */
  .graph-wrap { flex: 1; display: flex; flex-direction: column; overflow: hidden; position: relative; }
  .toolbar {
    display: flex; flex-wrap: wrap; align-items: center; gap: 8px;
    padding: 8px 14px; background: var(--panel); border-bottom: 1px solid var(--border);
  }
  .toolbar select, .toolbar input[type="text"] {
    background: var(--panel2); color: var(--text); border: 1px solid var(--border);
    border-radius: 6px; padding: 5px 9px; font-size: 12px; outline: none;
  }
  .toolbar input[type="text"]:focus { border-color: var(--blue); }
  .toolbar label {
    display: inline-flex; align-items: center; gap: 5px; font-size: 12px;
    color: var(--text); cursor: pointer; padding: 4px 8px; border-radius: 6px;
    background: var(--panel2); border: 1px solid var(--border); user-select: none;
  }
  .btn {
    background: var(--panel2); color: var(--text); border: 1px solid var(--border);
    border-radius: 6px; padding: 5px 10px; font-size: 12px; cursor: pointer;
  }
  .btn:hover { border-color: var(--blue); color: #fff; }
  #graphCanvas { flex: 1; width: 100%; height: 100%; display: block; cursor: grab; background: radial-gradient(circle at 50% 30%, #111c34 0%, #0b1120 75%); }
  #graphCanvas.dragging { cursor: grabbing; }
  .legend {
    position: absolute; left: 14px; bottom: 14px;
    background: rgba(17, 24, 39, 0.9); border: 1px solid var(--border);
    border-radius: 8px; padding: 8px 12px; display: flex; flex-wrap: wrap; gap: 12px;
    font-size: 11px; color: var(--muted); pointer-events: none;
  }
  .legend-item { display: flex; align-items: center; gap: 5px; }
  .dot { width: 9px; height: 9px; border-radius: 50%; display: inline-block; }

  /* Inspector Sidebar */
  .inspector {
    width: 370px; background: var(--panel); border-left: 1px solid var(--border);
    display: flex; flex-direction: column; overflow: hidden; flex-shrink: 0;
  }
  .inspector-hdr {
    padding: 12px 14px; border-bottom: 1px solid var(--border);
    display: flex; justify-content: space-between; align-items: flex-start; gap: 8px;
  }
  .inspector-hdr h2 { font-size: 14px; font-weight: 700; word-break: break-all; }
  .inspector-body { flex: 1; overflow-y: auto; padding: 12px 14px; display: flex; flex-direction: column; gap: 14px; }
  .sec-title {
    font-size: 11px; text-transform: uppercase; letter-spacing: 0.6px; color: var(--muted);
    margin-bottom: 6px; font-weight: 600; display: flex; justify-content: space-between;
  }
  .chip-list { display: flex; flex-wrap: wrap; gap: 5px; }
  .chip {
    font-size: 11px; padding: 3px 7px; border-radius: 5px; background: var(--panel2);
    border: 1px solid var(--border); color: var(--text); cursor: pointer;
    max-width: 100%; overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
  }
  .chip:hover { border-color: var(--blue); color: #fff; }
  .chip.raft { border-color: rgba(251,146,60,0.45); color: #fdba74; }
  .chip.unity { border-color: rgba(74,222,128,0.45); color: #86efac; }
  .chip.fmod { border-color: rgba(250,204,21,0.45); color: #fde047; }
  .chip.mod { border-color: rgba(248,113,113,0.45); color: #fca5a5; }
  .dep-row {
    display: flex; justify-content: space-between; align-items: center; gap: 8px;
    padding: 5px 8px; border-radius: 6px; background: rgba(30,41,59,0.65); margin-bottom: 4px;
    cursor: pointer; border: 1px solid transparent;
  }
  .dep-row:hover { border-color: var(--blue); }
  .dep-row .name { font-size: 12px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .dep-row .meta { font-size: 11px; color: var(--muted); flex-shrink: 0; }

  /* Matrix View */
  .scroll-pane { flex: 1; overflow: auto; padding: 16px 20px; }
  table.dsm { border-collapse: collapse; font-size: 11px; }
  table.dsm th, table.dsm td {
    border: 1px solid #1e293b; padding: 5px 7px; text-align: center; min-width: 34px;
  }
  table.dsm th.row-hdr { text-align: right; background: var(--panel); position: sticky; left: 0; z-index: 2; white-space: nowrap; }
  table.dsm th.col-hdr {
    background: var(--panel); position: sticky; top: 0; z-index: 3;
    writing-mode: vertical-rl; transform: rotate(180deg); max-height: 150px; padding: 8px 4px;
  }
  table.dsm td.cell { cursor: pointer; transition: transform 0.1s; }
  table.dsm td.cell:hover { outline: 2px solid #fff; z-index: 4; position: relative; }
  table.dsm td.diag { background: #1e293b; color: #475569; }
  table.dsm td.cycle-cell { box-shadow: inset 0 0 0 1.5px var(--red); }

  /* Coupling View */
  .split-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 18px; }
  .card {
    background: var(--panel); border: 1px solid var(--border); border-radius: 10px;
    padding: 14px; display: flex; flex-direction: column; gap: 10px;
  }
  .card h3 { font-size: 14px; font-weight: 700; display: flex; justify-content: space-between; align-items: center; }
  .bar-row {
    display: grid; grid-template-columns: 190px 1fr 68px; align-items: center; gap: 8px;
    padding: 4px 6px; border-radius: 5px; cursor: pointer;
  }
  .bar-row:hover { background: var(--panel2); }
  .bar-track { height: 8px; background: #1e293b; border-radius: 4px; overflow: hidden; }
  .bar-fill { height: 100%; border-radius: 4px; }
  .data-table { width: 100%; border-collapse: collapse; font-size: 12px; }
  .data-table th {
    text-align: left; padding: 8px 10px; background: var(--panel2); color: var(--muted);
    border-bottom: 1px solid var(--border); cursor: pointer; user-select: none; position: sticky; top: 0;
  }
  .data-table th:hover { color: #fff; }
  .data-table td { padding: 7px 10px; border-bottom: 1px solid #1e293b; }
  .data-table tr:hover td { background: rgba(30,41,59,0.55); }
  .mono { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 11.5px; }
  .empty { color: var(--muted); font-style: italic; font-size: 12px; }
  @media (max-width: 1100px) { .split-grid { grid-template-columns: 1fr; } .inspector { width: 300px; } }
</style>
</head>
<body>
<header>
  <div class="brand">
    <h1>Industrial Raft 依赖可视化分析</h1>
    <span class="badge" id="metaBadge"></span>
  </div>
  <div class="tabs">
    <button class="tab-btn active" data-tab="graph">1. 架构依赖图</button>
    <button class="tab-btn" data-tab="matrix">2. 模块依赖矩阵</button>
    <button class="tab-btn" data-tab="external">3. 游戏底层 &amp; Unity 透视</button>
    <button class="tab-btn" data-tab="health">4. 架构健康度 &amp; 指标</button>
  </div>
</header>

<div class="kpi-bar" id="kpiBar"></div>

<main>
  <!-- TAB 1: GRAPH -->
  <section class="view active" id="view-graph">
    <div class="graph-wrap">
      <div class="toolbar">
        <select id="granularitySel">
          <option value="submodule" selected>粒度: 子模块 (Submodules)</option>
          <option value="module">粒度: 大模块 (Modules)</option>
          <option value="file">粒度: 文件级 (Files)</option>
        </select>
        <select id="layoutSel">
          <option value="layered" selected>布局: 分层架构</option>
          <option value="force">布局: 力导向</option>
        </select>
        <select id="moduleFilterSel">
          <option value="ALL">筛选模块: 全部</option>
        </select>
        <label><input type="checkbox" id="chkRaft" checked /> <span style="color:var(--orange)">Raft 底层</span></label>
        <label><input type="checkbox" id="chkUnity" checked /> <span style="color:var(--green)">Unity 引擎</span></label>
        <label><input type="checkbox" id="chkOtherExt" checked /> <span style="color:var(--amber)">FMOD / Mod框架</span></label>
        <label><input type="checkbox" id="chkCyclesOnly" /> <span style="color:var(--red)">仅看循环依赖</span></label>
        <input type="text" id="searchInput" placeholder="搜索文件 / 模块 / Raft或Unity类型..." style="width:210px" />
        <button class="btn" id="btnResetView">重置视图</button>
      </div>
      <canvas id="graphCanvas"></canvas>
      <div class="legend">
        <div class="legend-item"><span class="dot" style="background:#60a5fa"></span>内部引用</div>
        <div class="legend-item"><span class="dot" style="background:#c084fc"></span>继承/接口</div>
        <div class="legend-item"><span class="dot" style="background:#fb923c"></span>Raft 游戏底层 (Assembly-CSharp)</div>
        <div class="legend-item"><span class="dot" style="background:#4ade80"></span>Unity 引擎 (UnityEngine.*)</div>
        <div class="legend-item"><span class="dot" style="background:#facc15"></span>FMOD / BepInEx / Harmony</div>
        <div class="legend-item"><span class="dot" style="background:#f87171"></span>循环依赖 / Harmony 补丁</div>
        <div class="legend-item"><span class="dot" style="background:#22d3ee"></span>纯 C# 无引擎依赖</div>
      </div>
    </div>
    <aside class="inspector" id="inspector">
      <div class="inspector-hdr">
        <div>
          <h2 id="inspTitle">点击左侧任意节点查看详情</h2>
          <div style="font-size:11px;color:var(--muted);margin-top:3px" id="inspSub">支持滚轮缩放、拖拽画布与拖拽节点</div>
        </div>
        <button class="btn" id="btnClearSel" style="display:none">清除</button>
      </div>
      <div class="inspector-body" id="inspBody">
        <div class="empty">点击任意模块、文件或外部底层节点，将高亮其上下游完整依赖链路，并展示具体的类型引用、行号、Raft 底层 API 与 Unity 模块依赖。</div>
      </div>
    </aside>
  </section>

  <!-- TAB 2: MATRIX -->
  <section class="view" id="view-matrix">
    <div class="scroll-pane">
      <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:12px;">
        <div>
          <h2 style="font-size:15px">子模块依赖结构矩阵 (DSM)</h2>
          <p style="font-size:12px;color:var(--muted);margin-top:2px">行 = 依赖方 (Source)，列 = 被依赖方 (Target) 及外部底层；红框表示双向/循环依赖；点击单元格查看明细</p>
        </div>
      </div>
      <div id="matrixContainer"></div>
    </div>
    <aside class="inspector" id="matrixInspector">
      <div class="inspector-hdr">
        <div>
          <h2 id="matTitle">点击矩阵单元格查看依赖明细</h2>
          <div style="font-size:11px;color:var(--muted);margin-top:3px" id="matSub"></div>
        </div>
      </div>
      <div class="inspector-body" id="matBody">
        <div class="empty">选择任意非零单元格，即可查看该模块对目标模块或底层引擎的全部文件级引用列表。</div>
      </div>
    </aside>
  </section>

  <!-- TAB 3: EXTERNAL COUPLING -->
  <section class="view" id="view-external">
    <div class="scroll-pane">
      <div style="display:flex;gap:10px;align-items:center;margin-bottom:14px;">
        <input type="text" id="extSearch" placeholder="过滤 Raft / Unity / FMOD 类型或文件路径..." style="width:320px;background:var(--panel);color:var(--text);border:1px solid var(--border);border-radius:6px;padding:6px 10px;" />
        <span style="font-size:12px;color:var(--muted)" id="extHint">点击任意外部类型条，可展开引用该类型的所有源码文件与行号</span>
      </div>
      <div class="split-grid">
        <div class="card">
          <h3><span>Raft 游戏底层依赖 (Assembly-CSharp)</span><span class="badge orange" id="raftCountBadge"></span></h3>
          <div class="chip-list" id="raftSublayerChips"></div>
          <div id="raftHotspots" style="max-height:420px;overflow-y:auto;"></div>
        </div>
        <div class="card">
          <h3><span>Unity 引擎依赖 (UnityEngine.*)</span><span class="badge green" id="unityCountBadge"></span></h3>
          <div class="chip-list" id="unitySublayerChips"></div>
          <div id="unityHotspots" style="max-height:420px;overflow-y:auto;"></div>
        </div>
      </div>
      <div id="extDetailCard" class="card" style="display:none;margin-bottom:16px;"></div>
      <div class="split-grid">
        <div class="card">
          <h3><span>Harmony 补丁挂接清单 ([HarmonyPatch])</span><span class="badge red" id="patchCountBadge"></span></h3>
          <div style="max-height:320px;overflow-y:auto;">
            <table class="data-table">
              <thead><tr><th>补丁文件</th><th>目标 Raft 类型</th><th>目标方法</th><th>行号</th></tr></thead>
              <tbody id="patchTableBody"></tbody>
            </table>
          </div>
        </div>
        <div class="card">
          <h3><span>反射耦合点 (AccessTools / Reflection)</span><span class="badge amber" id="reflCountBadge"></span></h3>
          <div style="max-height:320px;overflow-y:auto;">
            <table class="data-table">
              <thead><tr><th>源文件</th><th>目标类型</th><th>成员名</th><th>行号</th></tr></thead>
              <tbody id="reflTableBody"></tbody>
            </table>
          </div>
        </div>
      </div>
    </div>
  </section>

  <!-- TAB 4: HEALTH & METRICS -->
  <section class="view" id="view-health">
    <div class="scroll-pane">
      <div class="split-grid">
        <div class="card">
          <h3><span>循环依赖检测 (Strongly Connected Components)</span><span class="badge red" id="cycleBadge"></span></h3>
          <div id="cycleReport"></div>
        </div>
        <div class="card">
          <h3><span>Compat 隔离度检查 (业务层直连 Raft 底层 ≥3 类型)</span><span class="badge orange" id="leakBadge"></span></h3>
          <div id="leakReport" style="max-height:260px;overflow-y:auto;"></div>
        </div>
      </div>
      <div class="card" style="margin-bottom:16px;">
        <h3><span>纯 C# 无引擎依赖文件 (Headless / 单元测试友好)</span><span class="badge" id="pureBadge"></span></h3>
        <div class="chip-list" id="pureList"></div>
      </div>
      <div class="card">
        <h3><span>全量文件耦合度指标表 (点击表头排序)</span></h3>
        <div style="max-height:460px;overflow:auto;">
          <table class="data-table" id="metricsTable">
            <thead>
              <tr>
                <th data-sort="id">文件</th>
                <th data-sort="submodule">子模块</th>
                <th data-sort="loc">代码行</th>
                <th data-sort="fan_in">被依赖 (Fan-In)</th>
                <th data-sort="fan_out">依赖数 (Fan-Out)</th>
                <th data-sort="instability">不稳定性 I</th>
                <th data-sort="raft_cnt">Raft 类型</th>
                <th data-sort="unity_cnt">Unity 类型</th>
                <th data-sort="is_pure">纯 C#</th>
              </tr>
            </thead>
            <tbody id="metricsBody"></tbody>
          </table>
        </div>
      </div>
    </div>
  </section>
</main>

<script>
const DATA = __DATA_JSON__;

const MODULE_COLORS = {
  Core: "#38bdf8",
  Compat: "#f97316",
  Systems: "#3b82f6",
  Machines: "#a855f7",
  Client: "#ec4899",
  Items: "#14b8a6",
  Patches: "#ef4444",
  UI: "#eab308",
  Utils: "#64748b",
  Root: "#94a3b8",
};

const MODULE_LAYER = {
  Patches: 0, UI: 0, Client: 0,
  Items: 1, Machines: 1,
  Systems: 2,
  Core: 3, Utils: 3, Compat: 3,
  EXT: 4,
};

function esc(s) {
  return String(s).replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;").replace(/"/g,"&quot;");
}

// =========================================================================
// Header & KPI Bar
// =========================================================================
(function initHeader() {
  const s = DATA.summary;
  document.getElementById("metaBadge").textContent =
    (s.dll_metadata_loaded ? "DLL 元数据精确解析" : "源码启发式解析") + " · " + s.generated_at;

  const kpis = [
    { val: s.total_files, lbl: "C# 源文件", color: "#e2e8f0" },
    { val: s.total_loc.toLocaleString(), lbl: "有效代码行 (LOC)", color: "#e2e8f0" },
    { val: s.total_internal_edges, lbl: "文件级内部依赖边", color: "var(--blue)" },
    { val: s.pure_csharp_files, lbl: "纯 C# 无引擎文件", color: "var(--cyan)" },
    { val: s.raft_unique_types, lbl: "Raft 底层类型数", color: "var(--orange)" },
    { val: s.unity_unique_types, lbl: "Unity 引擎类型数", color: "var(--green)" },
    { val: s.harmony_patch_count, lbl: "Harmony 补丁点", color: "var(--red)" },
    { val: s.reflection_site_count, lbl: "反射耦合点", color: "var(--amber)" },
    { val: `${s.submodule_cycle_count} / ${s.file_cycle_count}`, lbl: "循环依赖 (子模块/文件)", color: s.file_cycle_count > 0 ? "var(--red)" : "var(--green)" },
  ];
  document.getElementById("kpiBar").innerHTML = kpis.map(k =>
    `<div class="kpi"><div class="val" style="color:${k.color}">${k.val}</div><div class="lbl">${k.lbl}</div></div>`
  ).join("");

  // Populate module filter
  const mods = [...new Set(DATA.files.map(f => f.module))].sort();
  const sel = document.getElementById("moduleFilterSel");
  mods.forEach(m => {
    const o = document.createElement("option");
    o.value = m; o.textContent = "仅模块: " + m;
    sel.appendChild(o);
  });
})();

// Tab switching
document.querySelectorAll(".tab-btn").forEach(btn => {
  btn.addEventListener("click", () => {
    document.querySelectorAll(".tab-btn").forEach(b => b.classList.remove("active"));
    document.querySelectorAll(".view").forEach(v => v.classList.remove("active"));
    btn.classList.add("active");
    document.getElementById("view-" + btn.dataset.tab).classList.add("active");
    if (btn.dataset.tab === "graph") { resizeCanvas(); drawGraph(); }
  });
});

// =========================================================================
// TAB 1: Interactive Dependency Graph (HTML5 Canvas)
// =========================================================================
const canvas = document.getElementById("graphCanvas");
const ctx = canvas.getContext("2d");
let G = { nodes: [], edges: [], nodeMap: {} };
let cam = { x: 0, y: 0, zoom: 1 };
let selectedId = null;
let hoverId = null;
let dragNode = null;
let isPanning = false;
let panStart = { x: 0, y: 0 };
let animReq = null;

function buildGraphModel() {
  const gran = document.getElementById("granularitySel").value;
  const modFilter = document.getElementById("moduleFilterSel").value;
  const showRaft = document.getElementById("chkRaft").checked;
  const showUnity = document.getElementById("chkUnity").checked;
  const showOther = document.getElementById("chkOtherExt").checked;
  const cyclesOnly = document.getElementById("chkCyclesOnly").checked;
  const q = document.getElementById("searchInput").value.trim().toLowerCase();

  const nodes = [];
  const edges = [];
  const nodeMap = {};

  function addNode(n) {
    nodes.push(n);
    nodeMap[n.id] = n;
  }

  const cycleSets = gran === "file" ? DATA.cycles.files : (gran === "module" ? DATA.cycles.modules : DATA.cycles.submodules);
  const inCycle = new Set(cycleSets.flat());

  if (gran === "submodule" || gran === "module") {
    const groupKey = gran === "module" ? "module" : "submodule";
    const groups = {};
    DATA.files.forEach(f => {
      if (modFilter !== "ALL" && f.module !== modFilter) return;
      const gid = f[groupKey];
      if (!groups[gid]) {
        groups[gid] = {
          id: gid, label: gid, module: f.module, kind: "internal",
          files: [], loc: 0, pureCount: 0,
          raftSubs: {}, unitySubs: {}, fmodRefs: 0, modRefs: 0,
        };
      }
      const g = groups[gid];
      g.files.push(f);
      g.loc += f.loc;
      if (f.is_pure) g.pureCount++;
      f.raft_types.forEach(t => { g.raftSubs[t.sublayer] = (g.raftSubs[t.sublayer] || 0) + t.count; });
      f.unity_types.forEach(t => { g.unitySubs[t.sublayer] = (g.unitySubs[t.sublayer] || 0) + t.count; });
      g.fmodRefs += f.fmod_types.reduce((a, b) => a + b.count, 0);
      g.modRefs += f.modloader_types.reduce((a, b) => a + b.count, 0);
    });

    Object.values(groups).forEach(g => {
      if (cyclesOnly && !inCycle.has(g.id)) return;
      addNode({
        id: g.id, label: g.label, sub: `${g.files.length} 文件 · ${g.loc} LOC`,
        kind: "internal", module: g.module, layer: MODULE_LAYER[g.module] ?? 2,
        color: MODULE_COLORS[g.module] || "#60a5fa",
        isPure: g.pureCount === g.files.length && g.files.length > 0,
        inCycle: inCycle.has(g.id),
        raw: g, w: 158, h: 46, x: 0, y: 0, vx: 0, vy: 0,
      });
    });

    const rawEdges = gran === "module" ? DATA.module_edges : DATA.submodule_edges;
    rawEdges.forEach(e => {
      if (nodeMap[e.source] && nodeMap[e.target]) {
        const isCyc = inCycle.has(e.source) && inCycle.has(e.target);
        edges.push({
          source: e.source, target: e.target, count: e.count, file_pairs: e.file_pairs,
          kind: isCyc ? "cycle" : (e.kinds.includes("inherits") ? "inherits" : "internal"),
        });
      }
    });

    // External layer nodes
    const extNodesNeeded = {};
    function ensureExt(id, label, cat, color) {
      if (!extNodesNeeded[id]) {
        extNodesNeeded[id] = { id, label, sub: cat, kind: "external", extCat: cat, layer: 4, color, w: 156, h: 42, x: 0, y: 0, vx: 0, vy: 0, refsFrom: [] };
      }
      return extNodesNeeded[id];
    }

    if (!cyclesOnly) {
      Object.values(groups).forEach(g => {
        if (!nodeMap[g.id]) return;
        if (showRaft) {
          Object.entries(g.raftSubs).forEach(([sub, cnt]) => {
            const eid = "EXT:RAFT:" + sub;
            const en = ensureExt(eid, "Raft · " + sub, "raft", "#fb923c");
            en.refsFrom.push({ source: g.id, count: cnt });
            edges.push({ source: g.id, target: eid, count: cnt, kind: "raft" });
          });
        }
        if (showUnity) {
          Object.entries(g.unitySubs).forEach(([sub, cnt]) => {
            const eid = "EXT:UNITY:" + sub;
            const en = ensureExt(eid, "Unity · " + sub, "unity", "#4ade80");
            en.refsFrom.push({ source: g.id, count: cnt });
            edges.push({ source: g.id, target: eid, count: cnt, kind: "unity" });
          });
        }
        if (showOther) {
          if (g.fmodRefs > 0) {
            const eid = "EXT:FMOD";
            const en = ensureExt(eid, "FMODUnity Audio", "fmod", "#facc15");
            en.refsFrom.push({ source: g.id, count: g.fmodRefs });
            edges.push({ source: g.id, target: eid, count: g.fmodRefs, kind: "fmod" });
          }
          if (g.modRefs > 0) {
            const eid = "EXT:MODLOADER";
            const en = ensureExt(eid, "BepInEx / Harmony", "modloader", "#f87171");
            en.refsFrom.push({ source: g.id, count: g.modRefs });
            edges.push({ source: g.id, target: eid, count: g.modRefs, kind: "modloader" });
          }
        }
      });
      Object.values(extNodesNeeded).forEach(addNode);
    }
  } else {
    // File level
    DATA.files.forEach(f => {
      if (modFilter !== "ALL" && f.module !== modFilter) return;
      if (cyclesOnly && !inCycle.has(f.id)) return;
      addNode({
        id: f.id, label: f.name.replace(/\.cs$/, ""), sub: `${f.submodule} · ${f.loc} LOC`,
        kind: "file", module: f.module, layer: MODULE_LAYER[f.module] ?? 2,
        color: MODULE_COLORS[f.module] || "#60a5fa",
        isPure: f.is_pure, inCycle: inCycle.has(f.id),
        raw: f, w: 148, h: 40, x: 0, y: 0, vx: 0, vy: 0,
      });
    });

    DATA.file_edges.forEach(e => {
      if (nodeMap[e.source] && nodeMap[e.target]) {
        const isCyc = inCycle.has(e.source) && inCycle.has(e.target);
        edges.push({
          source: e.source, target: e.target, count: e.count, symbols: e.symbols,
          kind: isCyc ? "cycle" : (e.kinds.includes("inherits") ? "inherits" : "internal"),
        });
      }
    });

    if (!cyclesOnly) {
      const extMap = {};
      function addFileExt(eid, label, cat, color, srcId, cnt) {
        if (!extMap[eid]) {
          extMap[eid] = { id: eid, label, sub: cat, kind: "external", extCat: cat, layer: 4, color, w: 150, h: 38, x: 0, y: 0, vx: 0, vy: 0, refsFrom: [] };
        }
        extMap[eid].refsFrom.push({ source: srcId, count: cnt });
        edges.push({ source: srcId, target: eid, count: cnt, kind: cat });
      }
      DATA.files.forEach(f => {
        if (!nodeMap[f.id]) return;
        if (showRaft && f.raft_types.length > 0) {
          const bySub = {};
          f.raft_types.forEach(t => bySub[t.sublayer] = (bySub[t.sublayer] || 0) + t.count);
          Object.entries(bySub).forEach(([s, c]) => addFileExt("EXT:RAFT:" + s, "Raft · " + s, "raft", "#fb923c", f.id, c));
        }
        if (showUnity && f.unity_types.length > 0) {
          const bySub = {};
          f.unity_types.forEach(t => bySub[t.sublayer] = (bySub[t.sublayer] || 0) + t.count);
          Object.entries(bySub).forEach(([s, c]) => addFileExt("EXT:UNITY:" + s, "Unity · " + s, "unity", "#4ade80", f.id, c));
        }
        if (showOther) {
          if (f.fmod_types.length > 0) addFileExt("EXT:FMOD", "FMODUnity", "fmod", "#facc15", f.id, f.fmod_types.length);
          if (f.modloader_types.length > 0) addFileExt("EXT:MODLOADER", "BepInEx/Harmony", "modloader", "#f87171", f.id, f.modloader_types.length);
        }
      });
      Object.values(extMap).forEach(addNode);
    }
  }

  // Search match flag
  if (q) {
    nodes.forEach(n => {
      let hit = n.id.toLowerCase().includes(q) || n.label.toLowerCase().includes(q);
      if (!hit && n.kind === "file") {
        hit = n.raw.types.some(t => t.name.toLowerCase().includes(q)) ||
              n.raw.raft_types.some(t => t.type.toLowerCase().includes(q)) ||
              n.raw.unity_types.some(t => t.type.toLowerCase().includes(q));
      } else if (!hit && n.kind === "internal") {
        hit = n.raw.files.some(f => f.id.toLowerCase().includes(q) || f.raft_types.some(t => t.type.toLowerCase().includes(q)) || f.unity_types.some(t => t.type.toLowerCase().includes(q)));
      }
      n.searchHit = hit;
    });
  } else {
    nodes.forEach(n => n.searchHit = false);
  }

  G = { nodes, edges, nodeMap };
  if (selectedId && !nodeMap[selectedId]) selectedId = null;
  layoutGraph();
  fitView();
  drawGraph();
}

function layoutGraph() {
  const mode = document.getElementById("layoutSel").value;
  const layers = {};
  G.nodes.forEach(n => {
    const l = n.layer ?? 2;
    (layers[l] = layers[l] || []).push(n);
  });

  const layerKeys = Object.keys(layers).map(Number).sort((a, b) => a - b);
  const rowGap = G.nodes.length > 60 ? 185 : 155;
  const colGap = G.nodes.length > 60 ? 175 : 195;

  layerKeys.forEach((lk, li) => {
    const arr = layers[lk];
    arr.sort((a, b) => (a.module || a.extCat || "").localeCompare(b.module || b.extCat || "") || a.label.localeCompare(b.label));
    // Wrap very wide layers into 2 sub-rows
    const maxPerRow = Math.max(6, Math.ceil(Math.sqrt(arr.length) * 2.2));
    arr.forEach((n, idx) => {
      const subRow = Math.floor(idx / maxPerRow);
      const col = idx % maxPerRow;
      const rowCount = Math.min(maxPerRow, arr.length - subRow * maxPerRow);
      n.x = (col - (rowCount - 1) / 2) * colGap;
      n.y = li * rowGap + subRow * 64;
    });
  });

  if (mode === "force") {
    const N = G.nodes.length;
    const iters = N > 80 ? 90 : 140;
    for (let it = 0; it < iters; it++) {
      for (let i = 0; i < N; i++) {
        const a = G.nodes[i];
        a.vx *= 0.82; a.vy *= 0.82;
        for (let j = i + 1; j < N; j++) {
          const b = G.nodes[j];
          let dx = a.x - b.x, dy = a.y - b.y;
          let d2 = dx * dx + dy * dy + 1;
          let d = Math.sqrt(d2);
          let f = 26000 / d2;
          let fx = (dx / d) * f, fy = (dy / d) * f;
          a.vx += fx; a.vy += fy; b.vx -= fx; b.vy -= fy;
        }
      }
      G.edges.forEach(e => {
        const a = G.nodeMap[e.source], b = G.nodeMap[e.target];
        if (!a || !b) return;
        let dx = b.x - a.x, dy = b.y - a.y;
        let d = Math.sqrt(dx * dx + dy * dy) + 1;
        let targetD = e.kind === "raft" || e.kind === "unity" ? 260 : 185;
        let f = (d - targetD) * 0.014;
        a.vx += (dx / d) * f; a.vy += (dy / d) * f;
        b.vx -= (dx / d) * f; b.vy -= (dy / d) * f;
      });
      G.nodes.forEach(n => {
        // Gentle vertical layer gravity
        const targetY = (n.layer ?? 2) * 165;
        n.vy += (targetY - n.y) * 0.015;
        n.x += Math.max(-25, Math.min(25, n.vx));
        n.y += Math.max(-25, Math.min(25, n.vy));
      });
    }
  }
}

function resizeCanvas() {
  const rect = canvas.getBoundingClientRect();
  const dpr = window.devicePixelRatio || 1;
  canvas.width = Math.max(1, rect.width * dpr);
  canvas.height = Math.max(1, rect.height * dpr);
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
}

function fitView() {
  resizeCanvas();
  if (G.nodes.length === 0) return;
  let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity;
  G.nodes.forEach(n => {
    minX = Math.min(minX, n.x - n.w / 2);
    maxX = Math.max(maxX, n.x + n.w / 2);
    minY = Math.min(minY, n.y - n.h / 2);
    maxY = Math.max(maxY, n.y + n.h / 2);
  });
  const rect = canvas.getBoundingClientRect();
  const pad = 55;
  const gw = Math.max(1, maxX - minX);
  const gh = Math.max(1, maxY - minY);
  cam.zoom = Math.min(1.15, Math.max(0.18, Math.min((rect.width - pad * 2) / gw, (rect.height - pad * 2) / gh)));
  cam.x = rect.width / 2 - ((minX + maxX) / 2) * cam.zoom;
  cam.y = rect.height / 2 - ((minY + maxY) / 2) * cam.zoom;
}

function screenToWorld(sx, sy) {
  return { x: (sx - cam.x) / cam.zoom, y: (sy - cam.y) / cam.zoom };
}

function drawRoundRect(x, y, w, h, r) {
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.lineTo(x + w - r, y);
  ctx.quadraticCurveTo(x + w, y, x + w, y + r);
  ctx.lineTo(x + w, y + h - r);
  ctx.quadraticCurveTo(x + w, y + h, x + w - r, y + h);
  ctx.lineTo(x + r, y + h);
  ctx.quadraticCurveTo(x, y + h, x, y + h - r);
  ctx.lineTo(x, y + r);
  ctx.quadraticCurveTo(x, y, x + r, y);
  ctx.closePath();
}

const EDGE_COLORS = {
  internal: "#60a5fa",
  inherits: "#c084fc",
  raft: "#fb923c",
  unity: "#4ade80",
  fmod: "#facc15",
  modloader: "#f87171",
  cycle: "#f43f5e",
};

function drawGraph() {
  const rect = canvas.getBoundingClientRect();
  ctx.clearRect(0, 0, rect.width, rect.height);
  ctx.save();
  ctx.translate(cam.x, cam.y);
  ctx.scale(cam.zoom, cam.zoom);

  const activeId = selectedId || hoverId;
  const connected = new Set();
  if (activeId) {
    connected.add(activeId);
    G.edges.forEach(e => {
      if (e.source === activeId) connected.add(e.target);
      if (e.target === activeId) connected.add(e.source);
    });
  }
  const hasSearch = document.getElementById("searchInput").value.trim().length > 0;

  // Draw edges
  G.edges.forEach(e => {
    const a = G.nodeMap[e.source], b = G.nodeMap[e.target];
    if (!a || !b) return;
    const isDirect = activeId && (e.source === activeId || e.target === activeId);
    const alpha = activeId ? (isDirect ? 0.92 : 0.06) : (G.edges.length > 260 ? 0.28 : 0.48);

    ctx.save();
    ctx.globalAlpha = alpha;
    ctx.strokeStyle = EDGE_COLORS[e.kind] || "#60a5fa";
    ctx.lineWidth = isDirect ? Math.min(3.5, 1.3 + Math.log2(e.count + 1) * 0.5) : Math.min(2.2, 0.8 + Math.log2(e.count + 1) * 0.35);
    if (e.kind === "cycle" || e.kind === "modloader") ctx.setLineDash([5, 4]);

    const dx = b.x - a.x, dy = b.y - a.y;
    const mx = (a.x + b.x) / 2 - dy * 0.08;
    const my = (a.y + b.y) / 2 + dx * 0.08;

    ctx.beginPath();
    ctx.moveTo(a.x, a.y);
    ctx.quadraticCurveTo(mx, my, b.x, b.y);
    ctx.stroke();

    // Arrowhead near target edge
    if (isDirect || G.edges.length < 220) {
      const t = 0.82;
      const px = (1 - t) * (1 - t) * a.x + 2 * (1 - t) * t * mx + t * t * b.x;
      const py = (1 - t) * (1 - t) * a.y + 2 * (1 - t) * t * my + t * t * b.y;
      const ang = Math.atan2(b.y - my, b.x - mx);
      const sz = isDirect ? 8 : 6;
      ctx.setLineDash([]);
      ctx.fillStyle = ctx.strokeStyle;
      ctx.beginPath();
      ctx.moveTo(px, py);
      ctx.lineTo(px - sz * Math.cos(ang - 0.4), py - sz * Math.sin(ang - 0.4));
      ctx.lineTo(px - sz * Math.cos(ang + 0.4), py - sz * Math.sin(ang + 0.4));
      ctx.closePath();
      ctx.fill();
    }
    ctx.restore();
  });

  // Draw nodes
  G.nodes.forEach(n => {
    const dim = (activeId && !connected.has(n.id)) || (hasSearch && !n.searchHit && n.id !== activeId);
    ctx.save();
    ctx.globalAlpha = dim ? 0.16 : 1.0;

    const x = n.x - n.w / 2, y = n.y - n.h / 2;
    drawRoundRect(x, y, n.w, n.h, 8);
    ctx.fillStyle = n.kind === "external" ? "#172033" : "#111827";
    ctx.fill();

    ctx.lineWidth = (n.id === selectedId || n.searchHit) ? 2.5 : (n.inCycle ? 2 : 1.2);
    ctx.strokeStyle = n.id === selectedId ? "#ffffff" : (n.searchHit ? "#22d3ee" : (n.inCycle ? "#f43f5e" : n.color));
    ctx.stroke();

    // Left color accent bar
    drawRoundRect(x + 1, y + 1, 5, n.h - 2, 3);
    ctx.fillStyle = n.isPure ? "#22d3ee" : n.color;
    ctx.fill();

    // Text
    ctx.fillStyle = "#f1f5f9";
    ctx.font = "600 12px -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif";
    ctx.textBaseline = "middle";
    let lbl = n.label;
    if (lbl.length > 20) lbl = lbl.slice(0, 19) + "…";
    ctx.fillText(lbl, x + 13, y + n.h * 0.36);

    ctx.fillStyle = "#94a3b8";
    ctx.font = "10.5px -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif";
    ctx.fillText(n.sub, x + 13, y + n.h * 0.72);

    ctx.restore();
  });

  ctx.restore();
}

function hitNode(wx, wy) {
  for (let i = G.nodes.length - 1; i >= 0; i--) {
    const n = G.nodes[i];
    if (wx >= n.x - n.w / 2 && wx <= n.x + n.w / 2 && wy >= n.y - n.h / 2 && wy <= n.y + n.h / 2) {
      return n;
    }
  }
  return null;
}

canvas.addEventListener("mousedown", e => {
  const rect = canvas.getBoundingClientRect();
  const w = screenToWorld(e.clientX - rect.left, e.clientY - rect.top);
  const hit = hitNode(w.x, w.y);
  if (hit) {
    dragNode = hit;
    selectedId = hit.id;
    renderInspector(hit);
    drawGraph();
  } else {
    isPanning = true;
    panStart = { x: e.clientX - cam.x, y: e.clientY - cam.y };
    canvas.classList.add("dragging");
  }
});

window.addEventListener("mousemove", e => {
  const rect = canvas.getBoundingClientRect();
  if (dragNode) {
    const w = screenToWorld(e.clientX - rect.left, e.clientY - rect.top);
    dragNode.x = w.x; dragNode.y = w.y;
    drawGraph();
    return;
  }
  if (isPanning) {
    cam.x = e.clientX - panStart.x;
    cam.y = e.clientY - panStart.y;
    drawGraph();
    return;
  }
  if (e.target === canvas) {
    const w = screenToWorld(e.clientX - rect.left, e.clientY - rect.top);
    const hit = hitNode(w.x, w.y);
    const newHover = hit ? hit.id : null;
    if (newHover !== hoverId) {
      hoverId = newHover;
      canvas.style.cursor = hit ? "pointer" : "grab";
      drawGraph();
    }
  }
});

window.addEventListener("mouseup", () => {
  dragNode = null; isPanning = false; canvas.classList.remove("dragging");
});

canvas.addEventListener("wheel", e => {
  e.preventDefault();
  const rect = canvas.getBoundingClientRect();
  const sx = e.clientX - rect.left, sy = e.clientY - rect.top;
  const factor = e.deltaY < 0 ? 1.12 : 0.89;
  const newZoom = Math.min(3.0, Math.max(0.15, cam.zoom * factor));
  cam.x = sx - (sx - cam.x) * (newZoom / cam.zoom);
  cam.y = sy - (sy - cam.y) * (newZoom / cam.zoom);
  cam.zoom = newZoom;
  drawGraph();
}, { passive: false });

function selectNodeById(id) {
  if (G.nodeMap[id]) {
    selectedId = id;
    renderInspector(G.nodeMap[id]);
    drawGraph();
  }
}

function renderInspector(node) {
  document.getElementById("inspTitle").textContent = node.label;
  document.getElementById("inspSub").textContent = node.id + (node.isPure ? " · 纯 C# 无引擎依赖" : "");
  document.getElementById("btnClearSel").style.display = "inline-block";

  const outEdges = G.edges.filter(e => e.source === node.id).sort((a, b) => b.count - a.count);
  const inEdges = G.edges.filter(e => e.target === node.id).sort((a, b) => b.count - a.count);

  let html = "";

  if (node.kind === "file") {
    const f = node.raw;
    html += `<div><div class="sec-title"><span>文件概览</span><span>${f.loc} LOC</span></div>
      <div class="chip-list">
        <span class="chip">模块: ${esc(f.submodule)}</span>
        <span class="chip">Fan-In: ${f.fan_in}</span>
        <span class="chip">Fan-Out: ${f.fan_out}</span>
        <span class="chip">不稳定性: ${f.instability}</span>
        ${f.is_pure ? '<span class="chip" style="border-color:var(--cyan);color:var(--cyan)">纯 C# Headless</span>' : ""}
      </div></div>`;

    if (f.types.length) {
      html += `<div><div class="sec-title"><span>声明类型 (${f.types.length})</span></div>
        <div class="chip-list">${f.types.map(t => `<span class="chip mono">${esc(t.kind)} ${esc(t.name)}${t.bases.length ? " : " + esc(t.bases.join(", ")) : ""}</span>`).join("")}</div></div>`;
    }
    if (f.raft_types.length) {
      html += `<div><div class="sec-title"><span style="color:var(--orange)">Raft 游戏底层 API (${f.raft_types.length})</span></div>
        <div class="chip-list">${f.raft_types.map(t => `<span class="chip raft mono" title="行: ${t.lines.join(",")}">${esc(t.type)} ×${t.count}</span>`).join("")}</div></div>`;
    }
    if (f.unity_types.length) {
      html += `<div><div class="sec-title"><span style="color:var(--green)">Unity 引擎 API (${f.unity_types.length})</span></div>
        <div class="chip-list">${f.unity_types.map(t => `<span class="chip unity mono" title="${esc(t.assembly)} · 行: ${t.lines.join(",")}">${esc(t.type)} ×${t.count}</span>`).join("")}</div></div>`;
    }
    if (f.fmod_types.length || f.modloader_types.length) {
      html += `<div><div class="sec-title"><span style="color:var(--amber)">FMOD / Mod 框架</span></div>
        <div class="chip-list">
          ${f.fmod_types.map(t => `<span class="chip fmod mono">${esc(t.type)} ×${t.count}</span>`).join("")}
          ${f.modloader_types.map(t => `<span class="chip mod mono">${esc(t.type)} ×${t.count}</span>`).join("")}
        </div></div>`;
    }
  } else if (node.kind === "internal") {
    const g = node.raw;
    html += `<div><div class="sec-title"><span>包含文件 (${g.files.length})</span><span>${g.loc} LOC</span></div>
      <div style="max-height:160px;overflow-y:auto;">${g.files.map(f =>
        `<div class="dep-row"><span class="name mono">${esc(f.name)}</span><span class="meta">${f.loc}L · R:${f.raft_types.length} U:${f.unity_types.length}</span></div>`
      ).join("")}</div></div>`;
  }

  if (outEdges.length) {
    html += `<div><div class="sec-title"><span>依赖外部 / 下游 (${outEdges.length})</span></div>` +
      outEdges.map(e => {
        const tn = G.nodeMap[e.target];
        return `<div class="dep-row" onclick="selectNodeById('${esc(e.target)}')">
          <span class="name">${esc(tn ? tn.label : e.target)}</span>
          <span class="meta">${e.count} refs</span></div>`;
      }).join("") + `</div>`;
  }

  if (inEdges.length) {
    html += `<div><div class="sec-title"><span>被谁依赖 (${inEdges.length})</span></div>` +
      inEdges.map(e => {
        const sn = G.nodeMap[e.source];
        return `<div class="dep-row" onclick="selectNodeById('${esc(e.source)}')">
          <span class="name">${esc(sn ? sn.label : e.source)}</span>
          <span class="meta">${e.count} refs</span></div>`;
      }).join("") + `</div>`;
  }

  document.getElementById("inspBody").innerHTML = html;
}

document.getElementById("btnClearSel").addEventListener("click", () => {
  selectedId = null;
  document.getElementById("btnClearSel").style.display = "none";
  document.getElementById("inspTitle").textContent = "点击左侧任意节点查看详情";
  document.getElementById("inspSub").textContent = "支持滚轮缩放、拖拽画布与拖拽节点";
  document.getElementById("inspBody").innerHTML = '<div class="empty">已清除选中状态。</div>';
  drawGraph();
});

["granularitySel", "layoutSel", "moduleFilterSel", "chkRaft", "chkUnity", "chkOtherExt", "chkCyclesOnly"].forEach(id => {
  document.getElementById(id).addEventListener("change", buildGraphModel);
});
document.getElementById("searchInput").addEventListener("input", buildGraphModel);
document.getElementById("btnResetView").addEventListener("click", () => { fitView(); drawGraph(); });
window.addEventListener("resize", () => { resizeCanvas(); drawGraph(); });

// =========================================================================
// TAB 2: Dependency Structure Matrix (DSM)
// =========================================================================
(function renderMatrix() {
  const subs = DATA.submodules.map(s => s.id);
  const extCols = ["Raft 底层", "Unity 引擎", "Mod框架", "FMOD"];
  const edgeMap = {};
  DATA.submodule_edges.forEach(e => { edgeMap[e.source + "->" + e.target] = e; });

  const subMeta = {};
  DATA.submodules.forEach(s => { subMeta[s.id] = s; });

  let html = `<table class="dsm"><thead><tr><th class="row-hdr">Source \\ Target</th>`;
  subs.forEach(c => { html += `<th class="col-hdr">${esc(c)}</th>`; });
  extCols.forEach(c => { html += `<th class="col-hdr" style="color:var(--orange)">${esc(c)}</th>`; });
  html += `</tr></thead><tbody>`;

  subs.forEach(r => {
    html += `<tr><th class="row-hdr">${esc(r)}</th>`;
    subs.forEach(c => {
      if (r === c) {
        html += `<td class="diag">·</td>`;
        return;
      }
      const e = edgeMap[r + "->" + c];
      const rev = edgeMap[c + "->" + r];
      if (!e) {
        html += `<td></td>`;
      } else {
        const alpha = Math.min(0.85, 0.16 + Math.log2(e.count + 1) * 0.1);
        const cls = rev ? "cell cycle-cell" : "cell";
        html += `<td class="${cls}" style="background:rgba(59,130,246,${alpha.toFixed(2)});color:#fff" onclick="inspectMatrixCell('${esc(r)}','${esc(c)}')">${e.count}</td>`;
      }
    });
    const sm = subMeta[r];
    const extVals = [
      { v: sm.raft_type_count, bg: "251,146,60", key: "raft" },
      { v: sm.unity_type_count, bg: "74,222,128", key: "unity" },
      { v: sm.modloader_refs, bg: "248,113,113", key: "modloader" },
      { v: sm.fmod_refs, bg: "250,204,21", key: "fmod" },
    ];
    extVals.forEach(ev => {
      if (!ev.v) { html += `<td></td>`; }
      else {
        const alpha = Math.min(0.8, 0.18 + Math.log2(ev.v + 1) * 0.11);
        html += `<td class="cell" style="background:rgba(${ev.bg},${alpha.toFixed(2)});color:#fff" onclick="inspectMatrixExt('${esc(r)}','${ev.key}')">${ev.v}</td>`;
      }
    });
    html += `</tr>`;
  });
  html += `</tbody></table>`;
  document.getElementById("matrixContainer").innerHTML = html;
})();

function inspectMatrixCell(srcSub, dstSub) {
  document.getElementById("matTitle").textContent = `${srcSub} → ${dstSub}`;
  const pairs = DATA.file_edges.filter(e => {
    const sf = DATA.files.find(f => f.id === e.source);
    const df = DATA.files.find(f => f.id === e.target);
    return sf && df && sf.submodule === srcSub && df.submodule === dstSub;
  }).sort((a, b) => b.count - a.count);
  document.getElementById("matSub").textContent = `${pairs.length} 条文件级依赖`;
  document.getElementById("matBody").innerHTML = pairs.map(p =>
    `<div class="dep-row" style="flex-direction:column;align-items:flex-start;">
      <div class="mono" style="color:#fff">${esc(p.source.split("/").pop())} → ${esc(p.target.split("/").pop())} <span style="color:var(--blue)">(×${p.count})</span></div>
      <div style="font-size:11px;color:var(--muted);margin-top:2px">符号: ${esc(p.symbols.join(", "))}</div>
    </div>`
  ).join("") || '<div class="empty">无记录</div>';
}

function inspectMatrixExt(srcSub, cat) {
  document.getElementById("matTitle").textContent = `${srcSub} → ${cat.toUpperCase()}`;
  const field = cat + "_types";
  const files = DATA.files.filter(f => f.submodule === srcSub && f[field].length > 0);
  document.getElementById("matSub").textContent = `${files.length} 个文件引用了 ${cat} 底层`;
  document.getElementById("matBody").innerHTML = files.map(f =>
    `<div style="margin-bottom:8px;">
      <div class="mono" style="color:#fff;margin-bottom:4px">${esc(f.name)}</div>
      <div class="chip-list">${f[field].map(t => `<span class="chip ${cat === 'raft' ? 'raft' : (cat === 'unity' ? 'unity' : 'fmod')} mono">${esc(t.type)} ×${t.count}</span>`).join("")}</div>
    </div>`
  ).join("") || '<div class="empty">无记录</div>';
}

// =========================================================================
// TAB 3: Raft & Unity Coupling Explorer
// =========================================================================
let extSubFilter = { raft: null, unity: null };

function renderExternalTab() {
  const q = document.getElementById("extSearch").value.trim().toLowerCase();
  const raftAll = DATA.external_hotspots.filter(h => h.category === "raft");
  const unityAll = DATA.external_hotspots.filter(h => h.category === "unity");

  document.getElementById("raftCountBadge").textContent = `${raftAll.length} 个类型`;
  document.getElementById("unityCountBadge").textContent = `${unityAll.length} 个类型`;

  function buildSubChips(list, cat, elId) {
    const counts = {};
    list.forEach(x => counts[x.sublayer] = (counts[x.sublayer] || 0) + 1);
    const cur = extSubFilter[cat];
    let html = `<span class="chip ${cur === null ? (cat === "raft" ? "raft" : "unity") : ""}" onclick="setExtSub('${cat}', null)">全部 (${list.length})</span>`;
    Object.entries(counts).sort((a, b) => b[1] - a[1]).forEach(([sub, cnt]) => {
      html += `<span class="chip ${cur === sub ? (cat === "raft" ? "raft" : "unity") : ""}" onclick="setExtSub('${cat}', '${esc(sub)}')">${esc(sub)} (${cnt})</span>`;
    });
    document.getElementById(elId).innerHTML = html;
  }

  function buildBars(list, cat, elId, color) {
    const cur = extSubFilter[cat];
    const filtered = list.filter(x => {
      if (cur && x.sublayer !== cur) return false;
      if (!q) return true;
      return x.type.toLowerCase().includes(q) || x.sublayer.toLowerCase().includes(q) || x.files.some(f => f.file.toLowerCase().includes(q));
    });
    const maxF = Math.max(1, ...filtered.map(x => x.files.length));
    document.getElementById(elId).innerHTML = filtered.map(x => {
      const pct = Math.max(4, Math.round((x.files.length / maxF) * 100));
      return `<div class="bar-row" onclick="showExtDetail('${cat}','${esc(x.type)}')">
        <span class="mono" title="${esc(x.sublayer)}">${esc(x.type)}</span>
        <div class="bar-track"><div class="bar-fill" style="width:${pct}%;background:${color}"></div></div>
        <span style="font-size:11px;color:var(--muted);text-align:right">${x.files.length}文件/${x.total_refs}次</span>
      </div>`;
    }).join("") || '<div class="empty">无匹配项</div>';
  }

  buildSubChips(raftAll, "raft", "raftSublayerChips");
  buildSubChips(unityAll, "unity", "unitySublayerChips");
  buildBars(raftAll, "raft", "raftHotspots", "var(--orange)");
  buildBars(unityAll, "unity", "unityHotspots", "var(--green)");

  // Harmony patches & Reflections
  document.getElementById("patchCountBadge").textContent = `${DATA.harmony_patches.length} 处`;
  document.getElementById("patchTableBody").innerHTML = DATA.harmony_patches
    .filter(p => !q || p.file.toLowerCase().includes(q) || p.target_type.toLowerCase().includes(q) || p.target_method.toLowerCase().includes(q))
    .map(p => `<tr><td class="mono">${esc(p.file)}</td><td class="mono" style="color:var(--orange)">${esc(p.target_type)}</td><td class="mono">${esc(p.target_method)}</td><td>${p.line}</td></tr>`).join("") || '<tr><td colspan="4" class="empty">无匹配项</td></tr>';

  document.getElementById("reflCountBadge").textContent = `${DATA.reflections.length} 处`;
  document.getElementById("reflTableBody").innerHTML = DATA.reflections
    .filter(r => !q || r.file.toLowerCase().includes(q) || r.target_type.toLowerCase().includes(q) || r.member.toLowerCase().includes(q))
    .map(r => `<tr><td class="mono">${esc(r.file)}</td><td class="mono" style="color:var(--amber)">${esc(r.target_type)}</td><td class="mono">${esc(r.member)}</td><td>${r.line}</td></tr>`).join("") || '<tr><td colspan="4" class="empty">无匹配项</td></tr>';
}

function setExtSub(cat, val) { extSubFilter[cat] = val; renderExternalTab(); }

function showExtDetail(cat, typeName) {
  const item = DATA.external_hotspots.find(h => h.category === cat && h.type === typeName);
  if (!item) return;
  const el = document.getElementById("extDetailCard");
  el.style.display = "flex";
  el.innerHTML = `
    <h3>
      <span><span class="mono" style="color:${cat === "raft" ? "var(--orange)" : "var(--green)"}">${esc(item.type)}</span> · ${esc(item.assembly)} (${esc(item.sublayer)})</span>
      <button class="btn" onclick="document.getElementById('extDetailCard').style.display='none'">关闭</button>
    </h3>
    <div style="font-size:12px;color:var(--muted)">共被 ${item.files.length} 个文件引用 ${item.total_refs} 次：</div>
    <div style="display:grid;grid-template-columns:repeat(auto-fill,minmax(320px,1fr));gap:6px;max-height:220px;overflow-y:auto;">
      ${item.files.map(f => `<div class="dep-row"><span class="mono name">${esc(f.file)}</span><span class="meta">×${f.count} (L${f.lines.slice(0,5).join(",")})</span></div>`).join("")}
    </div>`;
}
document.getElementById("extSearch").addEventListener("input", renderExternalTab);
renderExternalTab();

// =========================================================================
// TAB 4: Architecture Health & Sortable Metrics Table
// =========================================================================
(function renderHealthTab() {
  const totalCycles = DATA.cycles.modules.length + DATA.cycles.submodules.length + DATA.cycles.files.length;
  document.getElementById("cycleBadge").textContent = totalCycles === 0 ? "无循环依赖 ✓" : `${totalCycles} 组强连通分量`;

  let cHtml = "";
  const groups = [
    ["大模块级循环 (Modules)", DATA.cycles.modules],
    ["子模块级循环 (Submodules)", DATA.cycles.submodules],
    ["文件级循环 (Files)", DATA.cycles.files],
  ];
  groups.forEach(([title, list]) => {
    cHtml += `<div style="margin-bottom:8px;"><div class="sec-title"><span>${title}</span><span>${list.length}</span></div>`;
    if (list.length === 0) {
      cHtml += `<div style="color:var(--green);font-size:12px">✓ 无循环依赖</div>`;
    } else {
      cHtml += list.map(comp => `<div class="dep-row" style="border-color:rgba(248,113,113,0.4)"><span class="mono" style="white-space:normal;color:#fca5a5">${comp.map(esc).join(" ⇄ ")}</span></div>`).join("");
    }
    cHtml += `</div>`;
  });
  document.getElementById("cycleReport").innerHTML = cHtml;

  document.getElementById("leakBadge").textContent = `${DATA.raft_leak_files.length} 个文件`;
  document.getElementById("leakReport").innerHTML = DATA.raft_leak_files.map(r =>
    `<div class="dep-row" style="flex-direction:column;align-items:flex-start;">
      <div class="mono" style="color:#fff">${esc(r.file)} <span style="color:var(--orange)">(${r.raft_type_count} Raft 类型)</span></div>
      <div style="font-size:11px;color:var(--muted);margin-top:2px">${esc(r.raft_types.join(", "))}</div>
    </div>`
  ).join("") || '<div style="color:var(--green)">✓ 所有业务文件均通过 Compat 良好隔离</div>';

  const pureFiles = DATA.files.filter(f => f.is_pure);
  document.getElementById("pureBadge").textContent = `${pureFiles.length} / ${DATA.files.length} 文件`;
  document.getElementById("pureList").innerHTML = pureFiles.map(f =>
    `<span class="chip mono" style="border-color:rgba(34,211,238,0.45);color:var(--cyan)">${esc(f.id)} (${f.loc}L)</span>`
  ).join("") || '<div class="empty">暂无完全脱离 Unity/Raft 的文件</div>';
})();

let sortState = { key: "raft_cnt", dir: -1 };
function renderMetricsTable() {
  const rows = DATA.files.map(f => ({
    ...f, raft_cnt: f.raft_types.length, unity_cnt: f.unity_types.length,
  }));
  rows.sort((a, b) => {
    const av = a[sortState.key], bv = b[sortState.key];
    if (typeof av === "string") return av.localeCompare(bv) * sortState.dir;
    return ((av > bv ? 1 : (av < bv ? -1 : 0)) * sortState.dir);
  });
  document.getElementById("metricsBody").innerHTML = rows.map(f =>
    `<tr>
      <td class="mono">${esc(f.id)}</td>
      <td>${esc(f.submodule)}</td>
      <td>${f.loc}</td>
      <td>${f.fan_in}</td>
      <td>${f.fan_out}</td>
      <td>${f.instability.toFixed(2)}</td>
      <td style="color:${f.raft_cnt ? "var(--orange)" : "var(--muted)"}">${f.raft_cnt}</td>
      <td style="color:${f.unity_cnt ? "var(--green)" : "var(--muted)"}">${f.unity_cnt}</td>
      <td>${f.is_pure ? '<span style="color:var(--cyan)">✓ 纯 C#</span>' : ""}</td>
    </tr>`
  ).join("");
}

document.querySelectorAll("#metricsTable th[data-sort]").forEach(th => {
  th.addEventListener("click", () => {
    const k = th.dataset.sort;
    if (sortState.key === k) sortState.dir *= -1;
    else { sortState.key = k; sortState.dir = (k === "id" || k === "submodule") ? 1 : -1; }
    renderMetricsTable();
  });
});
renderMetricsTable();

// Boot Graph
buildGraphModel();
</script>
</body>
</html>
"""


def generate_html(data: Dict[str, object]) -> str:
    payload = json.dumps(data, ensure_ascii=False).replace("</", "<\\/")
    return HTML_TEMPLATE.replace("__DATA_JSON__", payload)


def main(argv: Optional[Sequence[str]] = None) -> int:
    repo_root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(
        description="解析 Industrial Raft C# 代码内部依赖与 Raft 游戏底层/Unity 引擎依赖，并生成交互式 HTML 可视化报告。"
    )
    parser.add_argument("--root", type=Path, default=repo_root, help="仓库根目录（默认自动定位）")
    parser.add_argument("--src", type=Path, default=None, help="C# 源码目录（默认 <root>/src/IndustrialRaft）")
    parser.add_argument("--csproj", type=Path, default=None, help=".csproj 文件路径（默认 <src>/IndustrialRaft.csproj）")
    parser.add_argument("--raft-dir", type=str, default=None, help="覆盖 Raft 安装目录以读取 Assembly-CSharp/UnityEngine DLL")
    parser.add_argument("-o", "--out", type=Path, default=None, help="输出 HTML 路径（默认 <root>/build/dependency-graph.html）")
    parser.add_argument("--json", type=Path, default=None, help="可选：同时导出结构化 JSON 数据")
    parser.add_argument("--no-dll", action="store_true", help="跳过 DLL 元数据扫描，仅使用内置符号表与源码启发式解析")
    parser.add_argument("--open", action="store_true", help="生成后在默认浏览器中自动打开可视化页面")
    args = parser.parse_args(argv)

    root = args.root.resolve()
    src_dir = (args.src or (root / "src" / "IndustrialRaft")).resolve()
    csproj_path = (args.csproj or (src_dir / "IndustrialRaft.csproj")).resolve()
    out_html = (args.out or (root / "build" / "dependency-graph.html")).resolve()

    if not src_dir.exists():
        print(f"[ERROR] 找不到源码目录: {src_dir}", file=sys.stderr)
        return 1

    data = analyze_project(
        src_dir=src_dir,
        csproj_path=csproj_path,
        raft_dir_override=args.raft_dir,
        use_dll=not args.no_dll,
    )

    out_html.parent.mkdir(parents=True, exist_ok=True)
    out_html.write_text(generate_html(data), encoding="utf-8")

    if args.json:
        json_path = args.json.resolve()
        json_path.parent.mkdir(parents=True, exist_ok=True)
        json_path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

    s = data["summary"]
    print("=" * 64)
    print("Industrial Raft 依赖可视化分析完成")
    print("=" * 64)
    print(f"源码目录       : {s['src_dir']}")
    print(f"DLL 元数据加载 : {'已加载 (精确模式)' if s['dll_metadata_loaded'] else '未加载 (回退模式)'}")
    print(f"C# 文件 / LOC  : {s['total_files']} 文件 / {s['total_loc']} 行有效代码 ({s['total_types']} 类型)")
    print(f"内部依赖边     : {s['total_internal_edges']} 条文件级引用")
    print(f"纯 C# 无引擎   : {s['pure_csharp_files']} 个文件 (Headless / 单元测试友好)")
    print(f"Raft 游戏底层  : {s['raft_unique_types']} 个独立类型 · {s['harmony_patch_count']} 处 Harmony 补丁 · {s['reflection_site_count']} 处反射")
    print(f"Unity 引擎     : {s['unity_unique_types']} 个独立类型")
    print(f"循环依赖 (SCC) : 大模块 {s['module_cycle_count']} 组 · 子模块 {s['submodule_cycle_count']} 组 · 文件 {s['file_cycle_count']} 组")
    print(f"可视化报告     : {out_html}")
    if args.json:
        print(f"JSON 数据      : {args.json.resolve()}")
    print("=" * 64)

    if args.open:
        webbrowser.open(out_html.as_uri())

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
