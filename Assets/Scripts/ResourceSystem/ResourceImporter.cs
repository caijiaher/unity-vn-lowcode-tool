using System;
using System.IO;
using SFB;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 资源导入服务。
    /// 用途：负责运行时文件选择、自动分类、复制到项目资源目录，并返回可直接写入现有配置字段的 storedPath。
    /// </summary>
    public sealed class ResourceImporter
    {
        // 用途：导入阶段允许创作者在同一个文件弹窗里选择图片、音频和其他常用资源，减少来回切换过滤器的成本。
        private static readonly ExtensionFilter[] ImportFilters =
        {
            new ExtensionFilter("支持的资源文件", "png", "jpg", "jpeg", "bmp", "ogg", "wav", "mp3", "flac", "aac", "m4a"),
            new ExtensionFilter("全部文件", "*")
        };

        public bool TryImportResource(
            string projectRootPath,
            out ResourceEntry importedEntry,
            out string errorMessage,
            string dialogTitle = "选择要导入的资源")
        {
            importedEntry = null;
            errorMessage = string.Empty;

            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath))
            {
                errorMessage = "当前未打开项目，无法导入资源。";
                return false;
            }

            string initialDirectory = DirectoryManager.Exists(PathManager.GetProjectAssetsDirectoryByRoot(normalizedProjectRootPath))
                ? PathManager.GetProjectAssetsDirectoryByRoot(normalizedProjectRootPath)
                : normalizedProjectRootPath;

            string[] selectedFiles = StandaloneFileBrowser.OpenFilePanel(dialogTitle, initialDirectory, ImportFilters, false);
            if (selectedFiles == null || selectedFiles.Length == 0 || string.IsNullOrWhiteSpace(selectedFiles[0]))
            {
                errorMessage = "未选择任何资源文件。";
                return false;
            }

            return TryImportAbsolutePath(normalizedProjectRootPath, selectedFiles[0], out importedEntry, out errorMessage);
        }

        public bool TryImportAbsolutePath(
            string projectRootPath,
            string sourceAbsolutePath,
            out ResourceEntry importedEntry,
            out string errorMessage)
        {
            importedEntry = null;
            errorMessage = string.Empty;

            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            string normalizedSourcePath = PathManager.NormalizePath(sourceAbsolutePath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath) || string.IsNullOrWhiteSpace(normalizedSourcePath))
            {
                errorMessage = "资源导入路径无效。";
                return false;
            }

            if (!FileManager.Exists(normalizedSourcePath))
            {
                errorMessage = $"未找到要导入的资源文件: {normalizedSourcePath}";
                return false;
            }

            string extension = ResourceClassifier.NormalizeExtension(Path.GetExtension(normalizedSourcePath));
            ResourceType resourceType = ResourceClassifier.ClassifyByExtension(extension);
            string targetDirectory = ResolveTargetDirectory(normalizedProjectRootPath, resourceType);
            DirectoryManager.CreateDirectory(targetDirectory);

            string targetPath = BuildUniqueTargetPath(targetDirectory, Path.GetFileName(normalizedSourcePath));
            FileManager.CopyFile(normalizedSourcePath, targetPath, overwrite: false);

            FileInfo fileInfo = new FileInfo(targetPath);
            importedEntry = new ResourceEntry
            {
                storedPath = PathManager.GetRelativePath(normalizedProjectRootPath, targetPath),
                absolutePath = targetPath,
                fileName = fileInfo.Name,
                extension = extension,
                resourceType = resourceType,
                isInsideProject = true,
                fileSizeBytes = fileInfo.Length,
                lastWriteTimeUtc = fileInfo.LastWriteTimeUtc.ToString("O")
            };
            return true;
        }

        private static string ResolveTargetDirectory(string projectRootPath, ResourceType resourceType)
        {
            switch (resourceType)
            {
                case ResourceType.Image:
                    return PathManager.GetProjectImageAssetsDirectoryByRoot(projectRootPath);

                case ResourceType.Audio:
                    return PathManager.GetProjectAudioAssetsDirectoryByRoot(projectRootPath);

                default:
                    return PathManager.GetProjectOtherAssetsDirectoryByRoot(projectRootPath);
            }
        }

        // 约束：首版不覆盖旧文件，而是自动追加编号，避免导入操作无提示地破坏已有资源引用。
        private static string BuildUniqueTargetPath(string targetDirectory, string originalFileName)
        {
            string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(originalFileName) ?? "resource";
            string extension = Path.GetExtension(originalFileName) ?? string.Empty;
            string candidatePath = PathManager.Combine(targetDirectory, originalFileName);
            if (!FileManager.Exists(candidatePath))
            {
                return candidatePath;
            }

            for (int index = 1; index < 10000; index++)
            {
                string candidateFileName = $"{fileNameWithoutExtension}_{index}{extension}";
                candidatePath = PathManager.Combine(targetDirectory, candidateFileName);
                if (!FileManager.Exists(candidatePath))
                {
                    return candidatePath;
                }
            }

            return PathManager.Combine(targetDirectory, $"{fileNameWithoutExtension}_{Guid.NewGuid():N}{extension}");
        }
    }
}
