using System;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 纯 C# 批处理分步出料步进器（零 Unity 依赖，可单测）：
    /// 供工业电弧炉（切割）、洗矿磁选机（刮板）、化学电解槽（剥片）共享，
    /// 将整批暂存产物按视觉步数均匀、无尾数丢失地转移到成品仓。
    /// </summary>
    public sealed class BatchDischargeStepper
    {
        public int PendingTotal { get; private set; }
        public int VisualSteps { get; private set; }
        public int VisualDone { get; private set; }
        public int Transferred { get; private set; }
        public bool StepTriggered { get; private set; }

        public bool IsActive
        {
            get { return VisualSteps > 0 && VisualDone < VisualSteps; }
        }

        public float RemainingFractionBeforeCurrentStep
        {
            get
            {
                if (VisualSteps <= 0) return 0f;
                float frac = 1f - ((float)VisualDone / VisualSteps);
                return frac < 0f ? 0f : frac;
            }
        }

        public float RemainingFractionAfterCurrentStep
        {
            get
            {
                if (VisualSteps <= 0) return 0f;
                float frac = 1f - ((float)(VisualDone + 1) / VisualSteps);
                return frac < 0f ? 0f : frac;
            }
        }

        public void Start(int totalCount, int maxVisualSteps)
        {
            if (totalCount <= 0)
            {
                Reset();
                return;
            }
            int clampedMax = maxVisualSteps < 1 ? 1 : maxVisualSteps;
            PendingTotal = totalCount;
            VisualSteps = totalCount < clampedMax ? totalCount : clampedMax;
            VisualDone = 0;
            Transferred = 0;
            StepTriggered = false;
        }

        public void Reset()
        {
            PendingTotal = 0;
            VisualSteps = 0;
            VisualDone = 0;
            Transferred = 0;
            StepTriggered = false;
        }

        /// <summary>
        /// 触发当前步的物料转移，返回本步应从暂存仓转入成品仓的数量。
        /// </summary>
        public int TriggerCurrentStep(int availableInMachine)
        {
            if (StepTriggered)
            {
                return 0;
            }
            StepTriggered = true;
            if (availableInMachine <= 0 || VisualSteps <= 0)
            {
                return 0;
            }

            int nextStepIndex = VisualDone + 1;
            int targetCumulative;
            if (nextStepIndex >= VisualSteps)
            {
                targetCumulative = PendingTotal;
            }
            else
            {
                targetCumulative = (int)Math.Ceiling((double)PendingTotal * nextStepIndex / VisualSteps);
            }

            int delta = targetCumulative - Transferred;
            if (delta < 0) delta = 0;
            if (delta > availableInMachine) delta = availableInMachine;
            if (nextStepIndex >= VisualSteps)
            {
                delta = availableInMachine;
            }

            Transferred += delta;
            return delta;
        }

        /// <summary>
        /// 结束当前步并推进计数；返回 true 表示所有步数已完成或机内已无剩余。
        /// </summary>
        public bool CompleteCurrentStep(int remainingInMachine)
        {
            VisualDone++;
            StepTriggered = false;
            return VisualDone >= VisualSteps || remainingInMachine <= 0;
        }
    }
}
