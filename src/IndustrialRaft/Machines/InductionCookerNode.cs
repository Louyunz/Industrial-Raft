using System;
using System.Collections.Generic;
using IndustrialRaft.Client.Presenters;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 烹饪锅燃料槽电磁炉逻辑节点（严格 S-C 架构：纯逻辑/状态/电网接入，零网格与材质代码）：
    /// 1. 挂载于原版 CookingTable_Pot，实现 IStatefulMachine（TypeId = "INDCOOK"）自动支持存档持久化与房主权威联机同步；
    /// 2. 未安装时完全不干扰原版木板燃料；安装后接入工业电网（支持甲板电缆自动并网及电缆连接头手动接线）；
    /// 3. 通电且未跳闸时通过 InductionCookerSharedPatches 为烹饪锅提供无限燃料（不消耗木板、不燃尽）；断电或跳闸时立即停止供热；
    /// 4. 视觉呈现全部委托给客户端专属 InductionCookerVisualPresenter（ServerOnly 角色零初始化）。
    /// </summary>
    public sealed class InductionCookerNode : MonoBehaviour, IStatefulMachine, IMachineDisplayName, IPowerConsumerNode
    {
        public PowerEndpointKind PowerKind { get { return PowerEndpointKind.InductionCooker; } }
        public bool IsPowerNodePlaced { get { return IsPlaced && IsInstalled; } }
        public Transform PowerNodeTransform { get { return transform; } }
        public bool CanResetPowerBreaker { get { return false; } }
        public bool HasDualPowerLeads { get { return true; } }
        public float CurrentPowerGridDemandW { get { return IsDemandingPower ? EffectiveDemandPowerW : 0f; } }
        public void SetGridPowerState(bool powered, bool tripped) { SetGridState(powered, tripped); }
        public Vector3 GetPowerWorldCenter() { return GetFuelSlotWorldPosition() + Vector3.up * 0.05f; }
        public Vector3 GetPowerCableBaseWorldPosition() { return GetCableBaseWorldPosition(); }
        public void GetPowerTerminalPositions(Vector3 towardWorldPoint, out Vector3 posRed, out Vector3 posBlue, out Vector3 posJunction, out Vector3 exitDir)
        {
            Transform t = TargetFuelNetwork != null ? TargetFuelNetwork.transform : transform;
            posRed = t.TransformPoint(new Vector3(-0.155f, 0.036f, 0.228f));
            posBlue = t.TransformPoint(new Vector3(-0.195f, 0.036f, 0.228f));
            posJunction = t.TransformPoint(new Vector3(-0.175f, 0.025f, 0.305f));
            exitDir = (t.forward - t.up * 0.20f).normalized;
        }

        public const string TypeId = "INDCOOK";

        private static readonly Dictionary<Fuel, InductionCookerNode> FuelLookup =
            new Dictionary<Fuel, InductionCookerNode>();

        private CookingTable_Pot _pot;
        private Fuel _fuel;
        private FuelNetwork _fuelNetwork;
        private bool _isPlaced;
        private bool _isInstalled;
        private bool _isPowered;
        private bool _isGridTripped;
        private bool _wasCooking;
        private bool _registeredInPowerGrid;

        public event Action OnVisualStateChanged;

        public string MachineTypeId
        {
            get { return TypeId; }
        }

        public string MachineDisplayName
        {
            get { return LocalizationStore.T("item.induction_cooker.name"); }
        }

        public bool IsPlaced
        {
            get { return _isPlaced; }
        }

        public Transform MachineTransform
        {
            get { return transform; }
        }

        public CookingTable_Pot CookingPot
        {
            get { return _pot; }
        }

        public Fuel TargetFuel
        {
            get { return _fuel; }
        }

        public FuelNetwork TargetFuelNetwork
        {
            get { return _fuelNetwork; }
        }

        public bool IsInstalled
        {
            get { return _isInstalled; }
        }

        public bool IsPowered
        {
            get { return _isPowered; }
        }

        public bool IsGridTripped
        {
            get { return _isGridTripped; }
        }

        public bool IsInfiniteFuelActive
        {
            get { return InductionCookerLogic.IsInfiniteFuelActive(_isInstalled, _isPowered, _isGridTripped); }
        }

        public bool IsPotCooking
        {
            get
            {
                if (_pot == null)
                {
                    return false;
                }
                return _pot.CurrentRecipe != null && _pot.Portions == 0;
            }
        }

        public bool IsActivelyHeating
        {
            get { return InductionCookerLogic.IsActivelyHeating(_isInstalled, _isPowered, _isGridTripped, IsPotCooking); }
        }

        public bool IsDemandingPower
        {
            get { return _isPlaced && _isInstalled; }
        }

        public float EffectiveDemandPowerW
        {
            get
            {
                return InductionCookerLogic.ComputeDemandPowerW(
                    _isInstalled,
                    IsPotCooking,
                    InductionCookerLogic.ActivePowerW,
                    InductionCookerLogic.StandbyPowerW);
            }
        }

        public static void ClearStaticCache()
        {
            FuelLookup.Clear();
        }

        public static InductionCookerNode FindByFuel(Fuel fuel)
        {
            if (fuel == null)
            {
                return null;
            }
            InductionCookerNode node;
            if (FuelLookup.TryGetValue(fuel, out node) && node != null)
            {
                return node;
            }
            CookingTable_Pot pot = fuel.GetComponentInParent<CookingTable_Pot>();
            if (pot != null)
            {
                return pot.GetComponent<InductionCookerNode>();
            }
            return null;
        }

        public static InductionCookerNode EnsureAttached(CookingTable_Pot pot)
        {
            if (pot == null)
            {
                return null;
            }
            InductionCookerNode node = pot.GetComponent<InductionCookerNode>();
            if (node == null)
            {
                node = pot.gameObject.AddComponent<InductionCookerNode>();
            }
            node.InitializeForPot(pot);
            return node;
        }

        public void InitializeForPot(CookingTable_Pot pot)
        {
            if (pot == null)
            {
                return;
            }
            _pot = pot;
            if (_fuelNetwork == null)
            {
                _fuelNetwork = pot.GetComponentInChildren<FuelNetwork>(true);
            }
            if (_fuel == null && _fuelNetwork != null)
            {
                _fuel = _fuelNetwork.Fuel != null ? _fuelNetwork.Fuel : _fuelNetwork.GetComponent<Fuel>();
            }
            if (_fuel == null)
            {
                _fuel = pot.GetComponentInChildren<Fuel>(true);
            }
            if (_fuel != null)
            {
                FuelLookup[_fuel] = this;
            }

            if (!_isPlaced)
            {
                _isPlaced = true;
                MachineStateRegistry.Register(this);

                if (RuntimeServices.HasClient)
                {
                    InductionCookerVisualPresenter presenter = gameObject.GetComponent<InductionCookerVisualPresenter>();
                    if (presenter == null)
                    {
                        presenter = gameObject.AddComponent<InductionCookerVisualPresenter>();
                    }
                    presenter.Bind(this);
                }

                NotifyVisualStateChanged();
            }
        }

        public Vector3 GetFuelSlotWorldPosition()
        {
            if (_fuelNetwork != null)
            {
                return _fuelNetwork.transform.position;
            }
            if (_fuel != null)
            {
                return _fuel.transform.position;
            }
            return transform.position + Vector3.up * 0.12f;
        }

        public Vector3 GetCableBaseWorldPosition()
        {
            return transform.position + transform.up * DeckCableNode.CableCenterHeight;
        }

        private static readonly string[] InductionRelayClips = { "induction_relay_tick.wav" };
        private bool _hasSyncedAudioOnce;
        private bool _wasInstalledAudio;

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            if (_hasSyncedAudioOnce && _isInstalled != _wasInstalledAudio)
            {
                RuntimeServices.Audio.PlayOneShot3D(
                    _isInstalled ? "induction_install.wav" : "induction_uninstall.wav",
                    GetFuelSlotWorldPosition(), 0.72f, 1.5f, 12.0f, 0.03f);
            }
            _wasInstalledAudio = _isInstalled;

            RuntimeServices.Audio.SyncMachineLoop(
                this,
                "induction_loop_heating.wav",
                _isInstalled && IsActivelyHeating,
                !_hasSyncedAudioOnce,
                TypeId,
                3,
                0.55f,
                1.5f,
                10.0f,
                1.0f,
                null,
                null,
                InductionRelayClips,
                2.5f,
                5.5f,
                0.45f);
            _hasSyncedAudioOnce = true;

            if (!_isInstalled)
            {
                return;
            }

            bool cookingNow = IsPotCooking;
            if (cookingNow != _wasCooking)
            {
                _wasCooking = cookingNow;
                PowerGridManager.RecalculatePowerGrid(0f);
                NotifyVisualStateChanged();
            }
        }

        public void SetGridState(bool powered, bool tripped)
        {
            bool changed = (_isPowered != powered) || (_isGridTripped != tripped);
            _isPowered = powered;
            _isGridTripped = tripped;

            if (_isInstalled && _fuel != null)
            {
                if (!IsInfiniteFuelActive && _fuel.IsBurning())
                {
                    _fuel.StopBurning();
                }
            }

            if (changed)
            {
                NotifyVisualStateChanged();
            }
        }

        public int GetRealFuelCount()
        {
            if (_fuel == null)
            {
                return 0;
            }
            if (GameReflection.FuelCount != null)
            {
                object val = GameReflection.FuelCount.GetValue(_fuel);
                if (val is int)
                {
                    int raw = (int)val;
                    return raw > 0 ? raw : 0;
                }
            }
            return _isInstalled ? 0 : _fuel.GetFuelCount();
        }

        private void SetInstalledInternal(bool installed)
        {
            if (_isInstalled == installed)
            {
                return;
            }

            _isInstalled = installed;
            _wasCooking = installed && IsPotCooking;

            if (_isInstalled)
            {
                if (_fuel != null)
                {
                    // 电磁炉占据原版燃料槽：清空底层残留木板/旧存档幽灵木板，防止拆下电磁炉后继续用隐藏燃料加热
                    if (GetRealFuelCount() != 0)
                    {
                        _fuel.SetFuelCount(0);
                    }
                    _fuel.ForceSetTimer(0f);
                    if (!IsInfiniteFuelActive && _fuel.IsBurning())
                    {
                        _fuel.StopBurning();
                    }
                }
                if (!_registeredInPowerGrid)
                {
                    _registeredInPowerGrid = true;
                    PowerGridManager.RegisterNode(this);
                }
                SuppressVanillaFuelEffects();
            }
            else
            {
                if (_registeredInPowerGrid)
                {
                    _registeredInPowerGrid = false;
                    PowerGridManager.UnregisterNode(this);
                }
                _isPowered = false;
                _isGridTripped = false;
                if (_fuel != null)
                {
                    _fuel.StopBurning();
                    if (GetRealFuelCount() <= 0)
                    {
                        _fuel.SetFuelCount(0);
                        _fuel.ForceSetTimer(0f);
                        SuppressVanillaFuelEffects();
                    }
                    else
                    {
                        _fuel.ForceSetTimer(_fuel.GetTimer());
                    }
                }
            }

            NotifyVisualStateChanged();
        }

        public void SuppressVanillaFuelEffects()
        {
            if (_fuel == null)
            {
                return;
            }

            if (GameReflection.FuelModels != null)
            {
                List<GameObject> models = GameReflection.FuelModels.GetValue(_fuel) as List<GameObject>;
                if (models != null)
                {
                    for (int i = 0; i < models.Count; i++)
                    {
                        if (models[i] != null && models[i].activeSelf)
                        {
                            models[i].SetActive(false);
                        }
                    }
                }
            }

            if (GameReflection.FuelParticleSystem != null)
            {
                ParticleSystem ps = GameReflection.FuelParticleSystem.GetValue(_fuel) as ParticleSystem;
                if (ps != null && ps.isPlaying)
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }

            if (GameReflection.FuelParticleController != null)
            {
                ParticleController pc = GameReflection.FuelParticleController.GetValue(_fuel) as ParticleController;
                if (pc != null)
                {
                    pc.StopParticles();
                }
            }

            if (GameReflection.FuelEventEmitter != null)
            {
                FMODUnity.StudioEventEmitter emitter = GameReflection.FuelEventEmitter.GetValue(_fuel) as FMODUnity.StudioEventEmitter;
                if (emitter != null && emitter.IsPlaying())
                {
                    emitter.Stop();
                }
            }
        }

        public void WriteState(Dictionary<string, string> data)
        {
            data["inst"] = StateCodec.FormatBool(_isInstalled);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            bool installed = StateCodec.GetBool(data, "inst", false);
            SetInstalledInternal(installed);
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;

            if (command == "install")
            {
                if (_isInstalled)
                {
                    return false;
                }
                SetInstalledInternal(true);
                return true;
            }

            if (command == "uninstall")
            {
                if (!_isInstalled)
                {
                    return false;
                }
                SetInstalledInternal(false);
                return true;
            }

            return false;
        }

        private void NotifyVisualStateChanged()
        {
            Action handler = OnVisualStateChanged;
            if (handler != null)
            {
                handler();
            }
        }

        private void OnDestroy()
        {
            if (_fuel != null)
            {
                InductionCookerNode mapped;
                if (FuelLookup.TryGetValue(_fuel, out mapped) && mapped == this)
                {
                    FuelLookup.Remove(_fuel);
                }
            }

            // 游戏运行中拆毁装有电磁炉的烹饪锅时，自动返还电磁炉至本地玩家背包（退局/读档不触发）
            if (_isPlaced && _isInstalled && RuntimeServices.HasClient
                && !RaftGameFacade.InMenuScene && !RaftGameFacade.IsGameLoading)
            {
                Network_Player localPlayer = RaftGameFacade.LocalPlayer;
                if (localPlayer != null && localPlayer.Inventory != null && !Cheat.UseGodMode)
                {
                    localPlayer.Inventory.AddItem(PluginInfo.ItemNameInductionCooker, 1);
                }
            }

            if (_registeredInPowerGrid)
            {
                _registeredInPowerGrid = false;
                PowerGridManager.UnregisterNode(this);
            }

            if (_isPlaced)
            {
                _isPlaced = false;
                MachineStateRegistry.Unregister(this);
            }
        }
    }
}
