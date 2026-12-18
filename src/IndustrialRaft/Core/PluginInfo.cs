namespace IndustrialRaft.Core
{
    public static class PluginInfo
    {
        public const string Guid = "com.industrialraft.core";
        public const string Name = "Industrial Raft";
        public const string Version = "0.1.0";

        // 预留 90000+ 号段作为 Industrial Raft 自定义物品与建筑 UniqueIndex，避免与原版冲突
        public const int ItemIndexWrench = 90001;
        public const int ItemIndexPrototypeGenerator = 90002;

        public const string ItemNameWrench = "IR_IndustrialWrench";
        public const string ItemNamePrototypeGenerator = "IR_Placeable_PrototypeGenerator";
    }
}
