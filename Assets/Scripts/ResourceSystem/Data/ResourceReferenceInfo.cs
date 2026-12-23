using System;
using System.Collections.Generic;

namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 资源引用聚合结果。
    /// 用途：汇总同一资源的全部反向引用，供详情区展示、删除警告和未引用筛选复用。
    /// </summary>
    [Serializable]
    public sealed class ResourceReferenceInfo
    {
        // 用途：与 ResourceEntry 对齐，作为聚合结果与资源条目关联的稳定键。
        public string storedPath = string.Empty;

        // 用途：快速判断资源是否仍被使用，以及在网格上显示引用计数。
        public int totalReferenceCount;

        // 用途：需要展开详情或删除前确认时，向创作者展示完整的引用来源列表。
        public List<ResourceReferenceItem> referenceItems = new List<ResourceReferenceItem>();
    }
}
