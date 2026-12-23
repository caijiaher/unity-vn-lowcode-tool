using System;
using System.IO;
using System.Linq;

namespace VisualNovelTool.Runtime.IO
{
    public static class DirectoryManager
    {
        public static bool Exists(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && Directory.Exists(path);
        }

        public static void CreateDirectory(string path)
        {
            ValidatePath(path);
            Directory.CreateDirectory(path);
        }

        public static string[] GetFiles(string path, string searchPattern = "*", bool recursive = false)
        {
            if (!Exists(path))
            {
                return Array.Empty<string>();
            }

            SearchOption searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            return Directory
                .GetFiles(path, searchPattern, searchOption)
                .Select(PathManager.NormalizePath)
                .OrderBy(filePath => filePath)
                .ToArray();
        }

        public static string[] GetDirectories(string path, string searchPattern = "*", bool recursive = false)
        {
            if (!Exists(path))
            {
                return Array.Empty<string>();
            }

            SearchOption searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            return Directory
                .GetDirectories(path, searchPattern, searchOption)
                .Select(PathManager.NormalizePath)
                .OrderBy(directoryPath => directoryPath)
                .ToArray();
        }

        public static void ClearDirectory(string path)
        {
            if (!Exists(path))
            {
                return;
            }

            // 清空时保留根目录本身，避免外部仍引用该目录时需要重新创建。
            string[] files = Directory.GetFiles(path);
            for (int i = 0; i < files.Length; i++)
            {
                File.Delete(files[i]);
            }

            string[] directories = Directory.GetDirectories(path);
            for (int i = 0; i < directories.Length; i++)
            {
                Directory.Delete(directories[i], true);
            }
        }

        public static void CopyDirectory(string sourcePath, string destinationPath, bool overwrite = true)
        {
            ValidatePath(sourcePath);
            ValidatePath(destinationPath);

            if (!Directory.Exists(sourcePath))
            {
                throw new DirectoryNotFoundException($"找不到源目录: {sourcePath}");
            }

            CopyDirectoryInternal(sourcePath, destinationPath, overwrite);
        }

        public static bool DeleteDirectory(string path, bool recursive = true)
        {
            if (!Exists(path))
            {
                return false;
            }

            Directory.Delete(path, recursive);
            return true;
        }

        private static void ValidatePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("目录路径不能为空。", nameof(path));
            }
        }

        private static void CopyDirectoryInternal(string sourcePath, string destinationPath, bool overwrite)
        {
            Directory.CreateDirectory(destinationPath);

            // 复制模板目录时先复制当前层文件，再递归复制子目录，避免遗漏根目录文件。
            string[] files = Directory.GetFiles(sourcePath);
            for (int i = 0; i < files.Length; i++)
            {
                string destinationFilePath = Path.Combine(destinationPath, Path.GetFileName(files[i]));
                File.Copy(files[i], destinationFilePath, overwrite);
            }

            string[] directories = Directory.GetDirectories(sourcePath);
            for (int i = 0; i < directories.Length; i++)
            {
                string destinationChildPath = Path.Combine(destinationPath, Path.GetFileName(directories[i]));
                CopyDirectoryInternal(directories[i], destinationChildPath, overwrite);
            }
        }
    }
}
