using System.Collections.Generic;
using FMODUnity;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines.Architecture
{
    /// <summary>
    /// 斜甲板木质双开门运行时节点：
    /// 1. 驱动左右门扇枢轴（LeftHingePivot / RightHingePivot）沿斜坡轴向甲板法线 +n 侧平滑对开 0°→95°；
    /// 2. 仅切换 block.onoffColliders 中的两块活动门扇碰撞体，避免被 BlockCollisionConsolidator 永久烘焙；
    /// 3. 复用原版木门 FMOD 音效，接入 MachineStateRegistry 实现存档持久化与房主权威联机同步。
    /// </summary>
    public sealed class SlopedRoofDoorNode : MonoBehaviour, IStatefulMachine
    {
        public bool isTallVariant;

        private bool _isPlaced;
        private bool _isOpen;
        private bool _hasAppliedInitialState;
        private float _animProgress;
        private bool _pendingCloseLatchSound;

        private Transform _leftHingePivot;
        private Transform _rightHingePivot;
        private BoxCollider _leftLeafCollider;
        private BoxCollider _rightLeafCollider;
        private Quaternion _baseHingeRotation = Quaternion.identity;
        private bool _refsResolved;

        private static bool _soundsCached;
        private static EventReference _erOpen;
        private static EventReference _erClose;
        private static EventReference _erCloseSqueal;

        public string MachineTypeId { get { return "SLOPEDOOR"; } }
        public bool IsPlaced { get { return _isPlaced; } }
        public Transform MachineTransform { get { return transform; } }
        public bool IsOpen { get { return _isOpen; } }

        public static void CacheVanillaDoorSounds(List<Item_Base> allItems)
        {
            if (_soundsCached || allItems == null)
            {
                return;
            }

            Item_Base vanillaDoorItem = ItemRegistryCompat.FindVanillaItem(allItems, "Block_Wall_Door_Wood");
            if (vanillaDoorItem == null || vanillaDoorItem.settings_buildable == null)
            {
                return;
            }

            Block doorPrefab = vanillaDoorItem.settings_buildable.GetBlockPrefab(DPS.Default);
            if (doorPrefab == null)
            {
                doorPrefab = vanillaDoorItem.settings_buildable.GetBlockPrefab(0);
            }
            if (doorPrefab == null)
            {
                return;
            }

            Door door = doorPrefab.GetComponentInChildren<Door>(true);
            if (door == null)
            {
                return;
            }

            _erOpen = door.er_Open;
            _erClose = door.er_Close;
            _erCloseSqueal = door.er_CloseSqueal;
            _soundsCached = true;
        }

        private static Quaternion ComputeBaseHingeRotation()
        {
            return Quaternion.LookRotation(
                new Vector3(0f, SlopedRoofDoorLogic.SingleRiseY, SlopedRoofDoorLogic.SingleRunZ),
                new Vector3(0f, SlopedRoofDoorLogic.SingleRunZ, -SlopedRoofDoorLogic.SingleRiseY));
        }

        private void Awake()
        {
            _baseHingeRotation = ComputeBaseHingeRotation();
            ResolveRuntimeRefs();
        }

        private void Start()
        {
            Block blk = GetComponent<Block>();
            if (!_isPlaced && blk != null && blk.hasBeenPlaced)
            {
                ActivateDoor();
            }
        }

        public void OnBlockPlaced()
        {
            ActivateDoor();
        }

        public void OnBlockPlacedInterface()
        {
            ActivateDoor();
        }

        private void ActivateDoor()
        {
            if (_isPlaced)
            {
                return;
            }
            _isPlaced = true;
            _baseHingeRotation = ComputeBaseHingeRotation();
            ResolveRuntimeRefs();
            MachineStateRegistry.Register(this);

            if (!_hasAppliedInitialState)
            {
                _animProgress = _isOpen ? 1f : 0f;
            }
            ApplyHingeAngles();
            UpdateLeafColliders();
        }

        private void OnDestroy()
        {
            MachineStateRegistry.Unregister(this);
        }

        public void ResolveRuntimeRefs()
        {
            Transform lt = transform.Find("LeftHingePivot");
            Transform rt = transform.Find("RightHingePivot");
            _leftHingePivot = lt;
            _rightHingePivot = rt;
            _leftLeafCollider = lt != null ? FindChildBoxCollider(lt, "LeftLeafCol") : null;
            _rightLeafCollider = rt != null ? FindChildBoxCollider(rt, "RightLeafCol") : null;
            _refsResolved = (_leftHingePivot != null || _rightHingePivot != null);
        }

        private static BoxCollider FindChildBoxCollider(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            return child != null ? child.GetComponent<BoxCollider>() : null;
        }

        private void Update()
        {
            if (!_isPlaced)
            {
                return;
            }

            float target = _isOpen ? 1f : 0f;
            if (Mathf.Approximately(_animProgress, target))
            {
                return;
            }

            float next = SlopedRoofDoorLogic.StepProgress(_animProgress, _isOpen, Time.deltaTime);
            bool reachedClosed = (_animProgress > 0f && next <= 0f && !_isOpen);
            _animProgress = next;

            ApplyHingeAngles();

            if (reachedClosed && _pendingCloseLatchSound)
            {
                _pendingCloseLatchSound = false;
                PlayDoorSound(_erClose);
            }
        }

        private void ApplyHingeAngles()
        {
            if (!_refsResolved)
            {
                ResolveRuntimeRefs();
            }

            float angleDeg = SlopedRoofDoorLogic.EvaluateSmoothAngleDeg(_animProgress);
            if (_leftHingePivot != null)
            {
                _leftHingePivot.localRotation = _baseHingeRotation * Quaternion.AngleAxis(angleDeg, Vector3.forward);
            }
            if (_rightHingePivot != null)
            {
                _rightHingePivot.localRotation = _baseHingeRotation * Quaternion.AngleAxis(-angleDeg, Vector3.forward);
            }
        }

        private void UpdateLeafColliders()
        {
            if (!_refsResolved)
            {
                ResolveRuntimeRefs();
            }

            bool solid = _isPlaced && !_isOpen;
            if (_leftLeafCollider != null)
            {
                _leftLeafCollider.enabled = solid;
            }
            if (_rightLeafCollider != null)
            {
                _rightLeafCollider.enabled = solid;
            }
        }

        private void PlayDoorSound(EventReference eventRef)
        {
            if (!RuntimeServices.HasClient || !_soundsCached || eventRef.IsNull)
            {
                return;
            }
            try
            {
                RuntimeManager.PlayOneShotAttached(eventRef, gameObject);
            }
            catch
            {
            }
        }

        public void RequestToggle()
        {
            if (!_isPlaced)
            {
                return;
            }
            string feedback;
            IndustrialNetworkSync.RequestMachineCommand(this, "toggle", null, out feedback);
        }

        public void WriteState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }
            data["open"] = SlopedRoofDoorLogic.EncodeOpenState(_isOpen);
        }

        public void ApplyState(Dictionary<string, string> data)
        {
            if (data == null)
            {
                return;
            }

            string raw;
            bool nextOpen = _isOpen;
            if (data.TryGetValue("open", out raw))
            {
                nextOpen = SlopedRoofDoorLogic.DecodeOpenState(raw, _isOpen);
            }

            if (!_hasAppliedInitialState)
            {
                _hasAppliedInitialState = true;
                _isOpen = nextOpen;
                _animProgress = _isOpen ? 1f : 0f;
                _pendingCloseLatchSound = false;
                ApplyHingeAngles();
                UpdateLeafColliders();
                return;
            }

            if (nextOpen != _isOpen)
            {
                _isOpen = nextOpen;
                UpdateLeafColliders();
                if (_isOpen)
                {
                    _pendingCloseLatchSound = false;
                    PlayDoorSound(_erOpen);
                }
                else
                {
                    _pendingCloseLatchSound = true;
                    PlayDoorSound(_erCloseSqueal);
                }
            }
        }

        public bool ExecuteHostCommand(string command, Dictionary<string, string> args, out string feedback)
        {
            feedback = string.Empty;
            if (command != "toggle")
            {
                return false;
            }

            _hasAppliedInitialState = true;
            _isOpen = !_isOpen;
            UpdateLeafColliders();
            if (_isOpen)
            {
                _pendingCloseLatchSound = false;
                PlayDoorSound(_erOpen);
            }
            else
            {
                _pendingCloseLatchSound = true;
                PlayDoorSound(_erCloseSqueal);
            }
            return true;
        }
    }

    /// <summary>
    /// 斜甲板双开门射线交互区：
    /// 使用自身 BoxCollider 的 ClosestPoint 计算距离，确保高门底部与顶部都能顺畅按 E 开关。
    /// </summary>
    public sealed class SlopedRoofDoorInteractZone : MonoBehaviour, IRaycastable
    {
        public SlopedRoofDoorNode ownerNode;
        private BoxCollider _zoneCollider;

        private void Awake()
        {
            ResolveOwner();
            _zoneCollider = GetComponent<BoxCollider>();
        }

        private void Start()
        {
            ResolveOwner();
            if (_zoneCollider == null)
            {
                _zoneCollider = GetComponent<BoxCollider>();
            }
        }

        private void ResolveOwner()
        {
            if (ownerNode == null || !transform.IsChildOf(ownerNode.transform))
            {
                SlopedRoofDoorNode found = GetComponentInParent<SlopedRoofDoorNode>();
                if (found != null)
                {
                    ownerNode = found;
                }
            }
        }

        public void OnIsRayed()
        {
            ResolveOwner();
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (ownerNode == null || !ownerNode.IsPlaced || localPlayer == null || RaftGameFacade.IsAnyMenuOpen)
            {
                return;
            }

            Transform cam = localPlayer.CameraTransform;
            Vector3 probePos = cam != null ? cam.position : localPlayer.transform.position;
            Vector3 targetPos = _zoneCollider != null ? _zoneCollider.ClosestPoint(probePos) : transform.position;
            float maxDist = Player.UseDistance + 1.0f;
            if ((probePos - targetPos).sqrMagnitude > maxDist * maxDist)
            {
                RaftGameFacade.HideHud(localPlayer);
                return;
            }

            string promptKey = ownerNode.IsOpen
                ? "hud.sloped_roof_door.prompt_close"
                : "hud.sloped_roof_door.prompt_open";
            RaftGameFacade.ShowInteractPrompt(LocalizationStore.T(promptKey), localPlayer);

            if (RaftGameFacade.IsInteractButtonDown())
            {
                ownerNode.RequestToggle();
            }
        }

        public void OnRayEnter()
        {
        }

        public void OnRayExit()
        {
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer != null)
            {
                RaftGameFacade.HideHud(localPlayer);
            }
        }
    }
}
