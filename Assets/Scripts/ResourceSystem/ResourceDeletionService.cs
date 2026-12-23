using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 资源删除服务。
    /// 用途：在真正删除磁盘文件前，统一校验项目归属和引用状态，并向 UI 返回可读的警告信息。
    /// 约束：首版只允许删除项目内资源，不自动重写任何 JSON 引用。
    /// </summary>
    public sealed class ResourceDeletionService
    {
        public bool TryDeleteResource(
            string projectRootPath,
            ResourceEntry resourceEntry,
            ResourceReferenceInfo referenceInfo,
            out string warningMessage,
            out string errorMessage)
        {
            warningMessage = string.Empty;
            errorMessage = string.Empty;

            if (resourceEntry == null)
            {
                errorMessage = "未找到要删除的资源。";
                return false;
            }

            if (!resourceEntry.isInsideProject || !PathManager.IsPathUnderRoot(projectRootPath, resourceEntry.absolutePath))
            {
                errorMessage = "当前资源位于项目外部，资源库不允许直接删除外部文件。";
                return false;
            }

            if (!FileManager.Exists(resourceEntry.absolutePath))
            {
                errorMessage = $"资源文件不存在: {resourceEntry.absolutePath}";
                return false;
            }

            int referenceCount = referenceInfo != null ? referenceInfo.totalReferenceCount : 0;
            if (referenceCount > 0)
            {
                warningMessage = $"当前资源仍被 {referenceCount} 处配置引用，删除前需要再次确认。";
            }

            return FileManager.DeleteFile(resourceEntry.absolutePath);
        }
    }
}
