using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Client.Services
{
    /// <summary>
    /// 客户端离散视觉特效服务：负责阳离子炮充能/光束/冲击帧及电弧炉蒸汽爆炸 VFX。
    /// 仅在 ListenHost / ClientOnly 角色装配，ServerOnly 下不会初始化。
    /// </summary>
    public sealed class ClientVfxService : IVfxService
    {
        public void PlayCationChargeCue(CationCannonNode cannon, Vector3 muzzleWorldPos)
        {
            CationImpactFrameOverlay.PlayTearSfxAtWorldPos(muzzleWorldPos);
        }

        public void PlayCationFire(CationCannonNode cannon, Vector3 targetWorldPos, bool hasTarget)
        {
            if (cannon == null)
            {
                return;
            }

            Vector3 startPos = cannon.GetMuzzleWorldPosition();
            GameObject vfxObj = new GameObject("IR_CationBeamVfx");
            CationBeamVfx fx = vfxObj.AddComponent<CationBeamVfx>();
            fx.Initialize(startPos, targetWorldPos);
        }

        public void PlayFurnaceExplosion(Vector3 worldPos)
        {
            FurnaceExplosionVfx.Spawn(worldPos);
            RuntimeServices.Audio.PlayOneShot3D("eaf_overload_explosion.wav", worldPos, 0.95f, 6.0f, 60.0f, 0.02f);
        }

        public void ClearImpactFramePreview()
        {
            CationImpactFrameOverlay.ClearPreview();
        }
    }
}
