using System;
using System.Collections.Generic;
using System.IO;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 项目资源扫描器。
    /// 用途：扫描当前项目 Assets 目录中的可用文件，并生成供资源库 UI 直接消费的标准条目列表。
    /// 约束：首版只扫描磁盘文件，不在扫描阶段生成缩略图，避免大项目下刷新阻塞。
    /// </summary>
    public sealed class ResourceScanner
    {
        // 约束：Unity 的 .meta 文件不是创作者可直接使用的资源，不应该进入资源库列表。
        private static readonly HashSet<string> IgnoredExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "meta"
        };

        public List<ResourceEntry> ScanProjectAssets(string projectRootPath)
        {
            List<ResourceEntry> entries = new List<ResourceEntry>();
            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath))
            {
                return entries;
            }

            string assetsDirectory = PathManager.GetProjectAssetsDirectoryByRoot(normalizedProjectRootPath);
            if (!DirectoryManager.Exists(assetsDirectory))
            {
                return entries;
            }

            string[] assetFiles = DirectoryManager.GetFiles(assetsDirectory, "*", true);
            for (int i = 0; i < assetFiles.Length; i++)
            {
                ResourceEntry entry = CreateEntry(normalizedProjectRootPath, assetFiles[i]);
                if (entry == null)
                {
                    continue;
                }

                entries.Add(entry);
            }

            entries.Sort(CompareEntries);
            return entries;
        }

        private static ResourceEntry CreateEntry(string projectRootPath, string absolutePath)
        {
            string normalizedAbsolutePath = PathManager.NormalizePath(absolutePath);
            if (string.IsNullOrWhiteSpace(normalizedAbsolutePath) || !FileManager.Exists(normalizedAbsolutePath))
            {
                return null;
            }

            string extension = ResourceClassifier.NormalizeExtension(Path.GetExtension(normalizedAbsolutePath));
            if (IgnoredExtensions.Contains(extension))
            {
                return null;
            }

            FileInfo fileInfo = new FileInfo(normalizedAbsolutePath);

            return new ResourceEntry
            {
                storedPath = PathManager.GetRelativePath(projectRootPath, normalizedAbsolutePath),
                absolutePath = normalizedAbsolutePath,
                fileName = fileInfo.Name,
                extension = extension,
                resourceType = ResourceClassifier.ClassifyByExtension(extension),
                isInsideProject = true,
                fileSizeBytes = fileInfo.Length,
                lastWriteTimeUtc = fileInfo.LastWriteTimeUtc.ToString("O")
            };
        }

        private static int CompareEntries(ResourceEntry left, ResourceEntry right)
        {
            int typeComparison = left.resourceType.CompareTo(right.resourceType);
            if (typeComparison != 0)
            {
                return typeComparison;
            }

            return string.Compare(left.fileName, right.fileName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
