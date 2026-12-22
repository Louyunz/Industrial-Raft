using System;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 弹射飞行物理控制器（挂在被发射的本地 Network_Player 身上，落地/入水后自动销毁）：
    /// - 原版 PersonController 会将 externalVelocity.xz 钳制在 maxExternalGroundedVelocity，
    ///   因此本组件负责驱动不受钳制的水平弹道速度，同时把垂直速度交由 PersonController.externalVelocity.y
    ///   与原版重力 (20 m/s^2)、风声、坠落计时与入水检测协同工作；
    /// - 生死有命摔死不管：完全不提供任何坠落减伤保护；若玩家以极高速度砸在硬地面（木筏/岛屿岩石）上，
    ///   在原版 HandleFalling (最高 50 点) 之外追加真实动能撞击伤害，瞄准大海落水则可安然生还。
    /// </summary>
    public sealed class EjectionFlightController : MonoBehaviour
    {
        private Network_Player _player;
        private PersonController _controller;
        private Vector3 _horizVelocity;
        private float _flightElapsed;
        private float _peakSpeedMps;
        private bool _active;

        private const float AirDragPerSec = 0.06f;
        private const float LaunchGraceSeconds = 0.22f;
        private const float MaxFlightSeconds = 30.0f;

        public void Launch(Network_Player player, Vector3 worldVelocity)
        {
            _player = player;
            _controller = player != null ? player.PersonController : null;
            if (_player == null || _controller == null)
            {
                Destroy(this);
                return;
            }

            _horizVelocity = new Vector3(worldVelocity.x, 0f, worldVelocity.z);
            _flightElapsed = 0f;
            _peakSpeedMps = worldVelocity.magnitude;
            _active = true;

            _player.transform.SetParent(null);
            _controller.enabled = true;
            _controller.IsMovementFree = true;
            if (_controller.controller != null)
            {
                _controller.controller.enabled = true;
            }
            _controller.SwitchControllerType(ControllerType.Ground);
            _controller.SetExternalVelocity(new Vector3(0f, worldVelocity.y, 0f), 0.35f);
        }

        private void Update()
        {
            if (!_active || _player == null || _controller == null)
            {
                Destroy(this);
                return;
            }

            if (_player.PlayerScript != null && _player.PlayerScript.IsDead)
            {
                FinishFlight(false);
                return;
            }

            if (!_controller.enabled || _controller.controller == null || !_controller.controller.enabled)
            {
                FinishFlight(false);
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }
            if (dt > 0.08f)
            {
                dt = 0.08f;
            }

            _flightElapsed += dt;

            // 检测是否已落水：入水安全生还
            if (_controller.controllerType == ControllerType.Water)
            {
                FinishFlight(true);
                return;
            }

            // 轻微空气阻力
            float dragFactor = Mathf.Max(0f, 1f - AirDragPerSec * dt);
            _horizVelocity *= dragFactor;

            Vector3 currentVel = new Vector3(_horizVelocity.x, _controller.externalVelocity.y, _horizVelocity.z);
            float curSpeed = currentVel.magnitude;
            if (curSpeed > _peakSpeedMps)
            {
                _peakSpeedMps = curSpeed;
            }

            // 驱动不受钳制的水平弹道位移
            CollisionFlags flags = _controller.controller.Move(_horizVelocity * dt);

            // 起飞保护期之后检测落地或高速撞墙
            if (_flightElapsed >= LaunchGraceSeconds)
            {
                bool hitGround = _controller.IsGrounded || (flags & CollisionFlags.Below) != 0;
                bool hitSideHard = (flags & CollisionFlags.Sides) != 0 && _horizVelocity.magnitude > 24f;

                if (hitGround || hitSideHard)
                {
                    float impactSpeed = currentVel.magnitude;
                    ApplyKineticImpactDamageIfLethal(impactSpeed);
                    FinishFlight(false);
                    return;
                }
            }

            if (_flightElapsed >= MaxFlightSeconds || _horizVelocity.sqrMagnitude < 0.25f)
            {
                FinishFlight(false);
            }
        }

        private void ApplyKineticImpactDamageIfLethal(float impactSpeedMps)
        {
            if (_player == null || _player.Stats == null || _player.PlayerScript == null || _player.PlayerScript.IsDead)
            {
                return;
            }
            if (_controller != null && _controller.controllerType == ControllerType.Water)
            {
                return;
            }

            float extraDmg = EjectionSeatLogic.ComputeImpactExtraDamage(impactSpeedMps, false);
            if (extraDmg > 0.1f)
            {
                _player.Stats.Damage(extraDmg, _player.transform.position, Vector3.up, EntityType.FallDamage, false);
            }
        }

        private void FinishFlight(bool landedInWater)
        {
            _active = false;
            Destroy(this);
        }
    }
}
