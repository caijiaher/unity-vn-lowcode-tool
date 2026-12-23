using System;
using System.IO;
using System.Text;

namespace VisualNovelTool.Runtime.IO
{
    public static class FileManager
    {
        // 统一使用 UTF-8 无 BOM，既适合运行时读取，也能减少外部文本工具识别差异。
        private static readonly UTF8Encoding Utf8Encoding = new UTF8Encoding(false);

        public static bool Exists(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
        }

        public static void WriteAllText(string path, string contents)
        {
            ValidatePath(path);
            EnsureParentDirectory(path);
            File.WriteAllText(path, contents ?? string.Empty, Utf8Encoding);
        }

        public static string ReadAllText(string path)
        {
            ValidateExistingFile(path);
            return File.ReadAllText(path, Utf8Encoding);
        }

        public static bool TryReadAllText(string path, out string contents)
        {
            if (!Exists(path))
            {
                contents = string.Empty;
                return false;
            }

            try
            {
                contents = ReadAllText(path);
                return true;
            }
            catch (Exception)
            {
                contents = string.Empty;
                return false;
            }
        }

        public static void WriteJson<T>(string path, T data, bool prettyPrint = true)
        {
            ValidatePath(path);
            EnsureParentDirectory(path);

            // 写入前先确保父目录存在，避免调用方必须自己重复处理目录创建逻辑。
            string json = JsonHelper.ToJson(data, prettyPrint);
            File.WriteAllText(path, json, Utf8Encoding);
        }

        public static T ReadJson<T>(string path)
        {
            ValidateExistingFile(path);
            string json = File.ReadAllText(path, Utf8Encoding);
            return JsonHelper.FromJson<T>(json);
        }

        public static bool TryReadJson<T>(string path, out T data)
        {
            if (!Exists(path))
            {
                data = default;
                return false;
            }

            try
            {
                data = ReadJson<T>(path);
                return true;
            }
            catch (Exception)
            {
                data = default;
                return false;
            }
        }

        public static void CopyFile(string sourcePath, string destinationPath, bool overwrite = true)
        {
            ValidateExistingFile(sourcePath);
            ValidatePath(destinationPath);
            EnsureParentDirectory(destinationPath);

            File.Copy(sourcePath, destinationPath, overwrite);
        }

        public static bool DeleteFile(string path)
        {
            if (!Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }

        private static void EnsureParentDirectory(string path)
        {
            string parentDirectory = Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(parentDirectory))
            {
                return;
            }

            Directory.CreateDirectory(parentDirectory);
        }

        private static void ValidateExistingFile(string path)
        {
            ValidatePath(path);

            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"找不到目标文件: {path}", path);
            }
        }

        private static void ValidatePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("文件路径不能为空。", nameof(path));
            }
        }
    }
}
