using System;

namespace VisualNovelTool.Runtime.Projects
{
    [Serializable]
    public sealed class ProjectConfig
    {
        // 项目唯一标识用于后续资源索引、最近项目记录和跨界面引用，创建后不应被重复生成。
        public string projectId;

        // 项目名称会直接显示在项目列表和主界面上，同时也默认作为项目文件夹名称。
        public string projectName;

        // 作者名称用于在项目浏览器中展示创作者信息，便于多个项目快速区分归属。
        public string authorName;

        // 模板标识记录项目来源模板，后续可用于差异初始化或升级兼容。
        public string templateId;

        // 设计分辨率宽度用于后续预览和导出时统一布局基准。
        public int resolutionWidth;

        // 设计分辨率高度用于后续预览和导出时统一布局基准。
        public int resolutionHeight;

        // 起始场景 ID 用于项目级预览和后续导出时确定默认入口；允许为空，但为空时无法直接从项目入口开播。

        // 创建时间用于列表排序和项目信息展示。
        public string createdAt;

        // 最后打开时间用于最近项目排序和工具级恢复逻辑。
        public string lastOpenedAt;

        // 数据版本用于未来做项目配置兼容升级。
        public string configVersion;

        public static ProjectConfig CreateNew(string projectName, string authorName, string templateId, int resolutionWidth, int resolutionHeight)
        {
            string utcNow = DateTime.UtcNow.ToString("O");

            return new ProjectConfig
            {
                projectId = Guid.NewGuid().ToString("N"),
                projectName = projectName?.Trim() ?? string.Empty,
                authorName = string.IsNullOrWhiteSpace(authorName) ? "未命名作者" : authorName.Trim(),
                templateId = templateId,
                resolutionWidth = resolutionWidth,
                resolutionHeight = resolutionHeight,
                createdAt = utcNow,
                lastOpenedAt = utcNow,
                configVersion = "1.0.0"
            };
        }

        public void MarkOpened()
        {
            lastOpenedAt = DateTime.UtcNow.ToString("O");
        }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(projectId)
                   && !string.IsNullOrWhiteSpace(projectName)
                   && !string.IsNullOrWhiteSpace(templateId)
                   && resolutionWidth > 0
                   && resolutionHeight > 0;
        }

        public string GetDisplayResolution()
        {
            return $"{resolutionWidth} x {resolutionHeight}";
        }
    }
}
