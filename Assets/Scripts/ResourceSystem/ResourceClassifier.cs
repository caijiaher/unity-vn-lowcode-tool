namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 资源分类器。
    /// 用途：根据扩展名把文件稳定归类为图片、音频或其他，为导入分发和类型筛选提供统一标准。
    /// </summary>
    public static class ResourceClassifier
    {
        public static ResourceType ClassifyByExtension(string extension)
        {
            string normalizedExtension = NormalizeExtension(extension);
            switch (normalizedExtension)
            {
                case "png":
                case "jpg":
                case "jpeg":
                case "bmp":
                    return ResourceType.Image;

                case "ogg":
                case "wav":
                case "mp3":
                case "flac":
                case "aac":
                case "m4a":
                    return ResourceType.Audio;

                default:
                    return ResourceType.Other;
            }
        }

        public static string NormalizeExtension(string extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return string.Empty;
            }

            string normalizedExtension = extension.Trim();
            if (normalizedExtension.StartsWith("."))
            {
                normalizedExtension = normalizedExtension.Substring(1);
            }

            return normalizedExtension.ToLowerInvariant();
        }
    }
}
