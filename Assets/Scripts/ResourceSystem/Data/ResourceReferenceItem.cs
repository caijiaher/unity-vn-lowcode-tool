using System;

namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 单条资源引用记录。
    /// 用途：明确指出“哪个配置文件的哪个字段”正在使用当前资源，便于删除前警告和人工排查。
    /// </summary>
    [Serializable]
    public sealed class ResourceReferenceItem
    {
        // 用途：区分项目、场景、角色或功能参数等不同来源，避免警告信息过于含糊。
        public string sourceType = string.Empty;

        // 用途：定位具体业务对象，例如 sceneId 或 characterId。
        public string sourceId = string.Empty;

        // 用途：在 UI 中显示更可读的来源名称，减少只看 ID 的理解成本。
        public string sourceName = string.Empty;

        // 用途：保留实际落盘 JSON 文件路径，便于联调和后续问题追踪。
        public string sourceFilePath = string.Empty;

        // 用途：说明该资源被哪个字段引用，避免创作者只知道“被使用”却不知道具体用途。
        public string fieldName = string.Empty;
    }
}
