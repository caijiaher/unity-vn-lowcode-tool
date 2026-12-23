using System;

namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 资源条目数据。
    /// 用途：统一描述当前项目可见资源的路径、类型、文件信息和归属状态。
    /// 约束：storedPath 是资源引用统计和回填配置时的主键，项目内资源优先使用相对路径。
    /// </summary>
    [Serializable]
    public sealed class ResourceEntry
    {
        // 用途：与现有场景、角色 JSON 中的资源字段保持同一表示方式，作为资源回选和引用统计的稳定键。
        public string storedPath = string.Empty;

        // 用途：供文件读写、预览和删除等底层操作直接访问磁盘文件。
        public string absolutePath = string.Empty;

        // 用途：在资源网格和详情区显示给创作者的人类可读名称。
        public string fileName = string.Empty;

        // 用途：按扩展名判断资源类型并决定导入目录、预览能力和默认图标。
        public string extension = string.Empty;

        // 用途：驱动资源类型标签和过滤逻辑。
        public ResourceType resourceType = ResourceType.Other;

        // 约束：只有项目内资源才允许由资源库直接删除，外部绝对路径资源只允许浏览和引用。
        public bool isInsideProject;

        // 用途：详情区展示基础文件信息，并为后续大文件优化保留依据。
        public long fileSizeBytes;

        // 用途：支持按最近修改时间排序和给创作者判断资源是否最新。
        public string lastWriteTimeUtc = string.Empty;
    }
}
