using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Characters.UI
{
    public sealed class SpritePreviewer
    {
        // 缩略图最大边长用于约束预览纹理内存占用，避免原图过大导致频繁刷新卡顿。
        private int thumbnailMaxSize = 256;

        // 预览目标支持 RawImage 与 Image 两种组件，便于兼容不同场景模板布局。
        private RawImage previewRawImage;
        private Image previewImage;

        // 可选状态文本用于展示“未设置/不存在/加载失败”等预览状态。
        private Text previewStatusText;

        private Texture2D loadedTexture;
        private Sprite loadedSprite;

        public void Initialize(
            RawImage targetRawImage,
            Image targetImage,
            Text targetStatusText = null,
            int maxThumbnailSize = 256)
        {
            previewRawImage = targetRawImage;
            previewImage = targetImage;
            previewStatusText = targetStatusText;
            thumbnailMaxSize = Mathf.Clamp(maxThumbnailSize, 32, 1024);
            ClearPreview();
        }

        public bool TryPreviewStoredPath(string storedPath, string projectRootPath, out string errorMessage)
        {
            string absolutePath = ResolveStoredAssetAbsolutePath(storedPath, projectRootPath);
            return TryPreviewAbsolutePath(absolutePath, out errorMessage);
        }

        // 预览入口统一走“读取 -> 生成缩略图 -> 应用 UI”，失败时会自动清空旧预览避免脏图残留。
        public bool TryPreviewAbsolutePath(string absolutePath, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(absolutePath))
            {
                ClearPreview("未设置预览图片");
                return false;
            }

            if (!TryLoadThumbnailFromAbsolutePath(absolutePath, thumbnailMaxSize, out Texture2D thumbnailTexture, out errorMessage))
            {
                ClearPreview("预览图片加载失败");
                return false;
            }

            ApplyPreviewTexture(thumbnailTexture);
            UpdateStatusText(Path.GetFileName(absolutePath));
            return true;
        }

        public void ClearPreview(string statusText = "")
        {
            ApplyPreviewTexture(null);
            UpdateStatusText(statusText);
        }

        public void Release()
        {
            ApplyPreviewTexture(null);
            previewRawImage = null;
            previewImage = null;
            previewStatusText = null;
        }

        public static bool TryLoadThumbnailFromStoredPath(
            string storedPath,
            string projectRootPath,
            int maxThumbnailSize,
            out Texture2D thumbnailTexture,
            out string errorMessage)
        {
            string absolutePath = ResolveStoredAssetAbsolutePath(storedPath, projectRootPath);
            return TryLoadThumbnailFromAbsolutePath(absolutePath, maxThumbnailSize, out thumbnailTexture, out errorMessage);
        }

        public static bool TryLoadThumbnailFromAbsolutePath(
            string absolutePath,
            int maxThumbnailSize,
            out Texture2D thumbnailTexture,
            out string errorMessage)
        {
            thumbnailTexture = null;
            errorMessage = string.Empty;

            string normalizedPath = PathManager.NormalizePath(absolutePath);
            if (string.IsNullOrWhiteSpace(normalizedPath))
            {
                errorMessage = "预览图片路径不能为空。";
                return false;
            }

            if (!FileManager.Exists(normalizedPath))
            {
                errorMessage = $"预览图片不存在: {normalizedPath}";
                return false;
            }

            try
            {
                byte[] imageData = File.ReadAllBytes(normalizedPath);
                Texture2D sourceTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!sourceTexture.LoadImage(imageData, false))
                {
                    UnityEngine.Object.Destroy(sourceTexture);
                    errorMessage = $"预览图片加载失败: {normalizedPath}";
                    return false;
                }

                thumbnailTexture = CreateThumbnailTexture(sourceTexture, Mathf.Clamp(maxThumbnailSize, 32, 1024));
                UnityEngine.Object.Destroy(sourceTexture);

                if (thumbnailTexture == null)
                {
                    errorMessage = $"预览缩略图生成失败: {normalizedPath}";
                    return false;
                }

                return true;
            }
            catch (Exception exception)
            {
                errorMessage = $"预览图片读取异常: {exception.Message}";
                return false;
            }
        }

        // 缩略图生成采用双线性采样，保证在压缩到固定边长后仍保留可辨识的预览细节。
        private static Texture2D CreateThumbnailTexture(Texture2D sourceTexture, int maxThumbnailSize)
        {
            if (sourceTexture == null)
            {
                return null;
            }

            int sourceWidth = Mathf.Max(1, sourceTexture.width);
            int sourceHeight = Mathf.Max(1, sourceTexture.height);
            float scale = Mathf.Min((float)maxThumbnailSize / sourceWidth, (float)maxThumbnailSize / sourceHeight, 1f);
            int thumbnailWidth = Mathf.Max(1, Mathf.RoundToInt(sourceWidth * scale));
            int thumbnailHeight = Mathf.Max(1, Mathf.RoundToInt(sourceHeight * scale));

            Texture2D thumbnailTexture = new Texture2D(thumbnailWidth, thumbnailHeight, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[thumbnailWidth * thumbnailHeight];

            for (int y = 0; y < thumbnailHeight; y++)
            {
                float v = (y + 0.5f) / thumbnailHeight;
                for (int x = 0; x < thumbnailWidth; x++)
                {
                    float u = (x + 0.5f) / thumbnailWidth;
                    pixels[y * thumbnailWidth + x] = sourceTexture.GetPixelBilinear(u, v);
                }
            }

            thumbnailTexture.SetPixels(pixels);
            thumbnailTexture.Apply(false, false);
            return thumbnailTexture;
        }

        private void ApplyPreviewTexture(Texture2D texture)
        {
            if (loadedSprite != null)
            {
                UnityEngine.Object.Destroy(loadedSprite);
                loadedSprite = null;
            }

            if (loadedTexture != null)
            {
                UnityEngine.Object.Destroy(loadedTexture);
                loadedTexture = null;
            }

            loadedTexture = texture;

            if (previewRawImage != null)
            {
                previewRawImage.texture = loadedTexture;
                previewRawImage.color = loadedTexture != null
                    ? Color.white
                    : new Color(1f, 1f, 1f, 0f);
            }

            if (previewImage != null)
            {
                if (loadedTexture != null)
                {
                    loadedSprite = Sprite.Create(
                        loadedTexture,
                        new Rect(0f, 0f, loadedTexture.width, loadedTexture.height),
                        new Vector2(0.5f, 0.5f));
                }

                previewImage.sprite = loadedSprite;
                previewImage.preserveAspect = true;
                previewImage.color = loadedSprite != null
                    ? Color.white
                    : new Color(1f, 1f, 1f, 0f);
            }
        }

        private void UpdateStatusText(string message)
        {
            if (previewStatusText == null)
            {
                return;
            }

            previewStatusText.text = message ?? string.Empty;
        }

        public static string ResolveStoredAssetAbsolutePath(string storedPath, string projectRootPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath))
            {
                return string.Empty;
            }

            if (Path.IsPathRooted(storedPath))
            {
                return PathManager.NormalizePath(storedPath);
            }

            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath))
            {
                return PathManager.NormalizePath(storedPath);
            }

            return PathManager.Combine(normalizedProjectRootPath, storedPath);
        }
    }
}
