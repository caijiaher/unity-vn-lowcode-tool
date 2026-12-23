using System;
using System.Collections.Generic;
using System.IO;
using SFB;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.ResourceManagement;
using VisualNovelTool.Runtime.ResourceManagement.UI;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    /// <summary>
    /// 场景面板的功能内联编辑分块。
    /// 用途：集中处理功能定义注册、内联控件构建和保存落盘，避免主面板继续膨胀。
    /// </summary>
    public sealed partial class SceneListPanel
    {
        private void InitializeInlineFeatureEditors()
        {
            inlineFeatureEditors.Clear();
            IReadOnlyList<SceneFeatureDefinition> featureDefinitions = SceneFeatureDefinitionRegistry.GetDefinitions();
            for (int i = 0; i < featureDefinitions.Count; i++)
            {
                RegisterInlineFeatureEditor(featureDefinitions[i]);
            }
        }

        private void RegisterInlineFeatureEditor(ISceneFeatureInlineEditor inlineEditor)
        {
            if (inlineEditor == null)
            {
                return;
            }

            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(inlineEditor.FeatureId);
            if (string.IsNullOrWhiteSpace(normalizedFeatureId))
            {
                return;
            }

            inlineFeatureEditors[normalizedFeatureId] = inlineEditor;
        }

        private void BuildInlineFeatureEditor(Button itemButton, SceneFeatureConfig featureConfig, Font editorFont)
        {
            if (itemButton == null || featureConfig == null || selectedSceneEntry?.SceneConfig == null)
            {
                return;
            }

            RectTransform editorRoot = EnsureFeatureEditorRoot(itemButton);
            ClearFeatureEditorRoot(editorRoot);

            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
            if (inlineFeatureEditors.TryGetValue(normalizedFeatureId, out ISceneFeatureInlineEditor inlineEditor))
            {
                SceneFeatureInlineEditorContext context = CreateInlineEditorContext(editorRoot, editorFont, featureConfig);
                inlineEditor.Build(context);
                AppendSupplementalResourceLibraryButtons(editorRoot, featureConfig);
            }
            else
            {
                CreateEditorText(editorRoot, editorFont, "该功能暂未提供内联编辑。", 14,
                    new Color(0.92f, 0.79f, 0.37f, 1f));
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(editorRoot);
            LayoutElement itemLayoutElement = itemButton.GetComponent<LayoutElement>() ?? itemButton.gameObject.AddComponent<LayoutElement>();
            float preferredEditorHeight = LayoutUtility.GetPreferredHeight(editorRoot);
            itemLayoutElement.preferredHeight = Mathf.Max(116f, 78f + preferredEditorHeight);
            itemLayoutElement.minHeight = itemLayoutElement.preferredHeight;
        }

        private SceneFeatureInlineEditorContext CreateInlineEditorContext(
            RectTransform editorRoot,
            Font editorFont,
            SceneFeatureConfig featureConfig)
        {
            return new SceneFeatureInlineEditorContext(
                editorRoot,
                editorFont,
                selectedSceneEntry.SceneConfig,
                featureConfig,
                TryPersistSelectedSceneConfig,
                SelectFeatureAssetFile,
                SelectFeatureResourceFromLibrary,
                CreateEditorText,
                CreateEditorInputField,
                CreateEditorButtonRow,
                CreateEditorButton,
                GetDisplayValue,
                (message, isError) => ShowStatus(message, isError, logToConsole: false));
        }

        // 用途：保留一个补充扩展点，后续若某些功能需要在定义类外再注入附加按钮，可继续在这里局部扩展。
        private void AppendSupplementalResourceLibraryButtons(RectTransform editorRoot, SceneFeatureConfig featureConfig)
        {
        }

        private void SelectFeatureResourceFromLibrary(
            ResourceType resourceType,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string dialogTitle)
        {
            if (assignStoredPath == null)
            {
                return;
            }

            ResourceBrowserOverlayPanel resourceBrowserOverlayPanel = GetComponent<ResourceBrowserOverlayPanel>();
            if (resourceBrowserOverlayPanel == null)
            {
                ShowStatus("资源库选择弹层缺失。", true);
                return;
            }

            resourceBrowserOverlayPanel.Show(dialogTitle, resourceType, currentStoredPath, storedPath =>
            {
                assignStoredPath(storedPath ?? string.Empty);
            });
        }

        private RectTransform EnsureFeatureEditorRoot(Button itemButton)
        {
            Transform existingRoot = itemButton.transform.Find("FeatureEditorRoot");
            if (existingRoot != null)
            {
                return (RectTransform)existingRoot;
            }

            GameObject rootObject = new GameObject(
                "FeatureEditorRoot",
                typeof(RectTransform),
                typeof(VerticalLayoutGroup),
                typeof(ContentSizeFitter));
            RectTransform rootRectTransform = rootObject.GetComponent<RectTransform>();
            rootRectTransform.SetParent(itemButton.transform, false);
            rootRectTransform.anchorMin = new Vector2(0f, 1f);
            rootRectTransform.anchorMax = new Vector2(1f, 1f);
            rootRectTransform.pivot = new Vector2(0.5f, 1f);
            rootRectTransform.anchoredPosition = new Vector2(0f, -40f);
            rootRectTransform.sizeDelta = new Vector2(-24f, 0f);

            VerticalLayoutGroup layoutGroup = rootObject.GetComponent<VerticalLayoutGroup>();
            layoutGroup.padding = new RectOffset(0, 0, 0, 0);
            layoutGroup.spacing = 6f;
            layoutGroup.childAlignment = TextAnchor.UpperLeft;
            layoutGroup.childControlWidth = true;
            layoutGroup.childControlHeight = true;
            layoutGroup.childForceExpandWidth = true;
            layoutGroup.childForceExpandHeight = false;

            ContentSizeFitter contentSizeFitter = rootObject.GetComponent<ContentSizeFitter>();
            contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return rootRectTransform;
        }

        private void ClearFeatureEditorRoot(RectTransform editorRoot)
        {
            if (editorRoot == null)
            {
                return;
            }

            for (int i = editorRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(editorRoot.GetChild(i).gameObject);
            }
        }

        private Text CreateEditorText(RectTransform parent, Font font, string text, int fontSize, Color color)
        {
            GameObject textObject = new GameObject(
                "EditorText",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Text),
                typeof(LayoutElement));
            RectTransform textRectTransform = textObject.GetComponent<RectTransform>();
            textRectTransform.SetParent(parent, false);

            Text uiText = textObject.GetComponent<Text>();
            uiText.font = font ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            uiText.fontSize = fontSize;
            uiText.alignment = TextAnchor.MiddleLeft;
            uiText.color = color;
            uiText.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiText.verticalOverflow = VerticalWrapMode.Overflow;
            uiText.supportRichText = false;
            uiText.text = text;

            LayoutElement layoutElement = textObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = Mathf.Max(20f, fontSize + 8f);
            return uiText;
        }

        private InputField CreateEditorInputField(
            RectTransform parent,
            Font font,
            string placeholder,
            string value,
            bool multiLine,
            Action<string> onEndEdit)
        {
            GameObject inputObject = new GameObject(
                "EditorInputField",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(InputField),
                typeof(LayoutElement));
            RectTransform inputRectTransform = inputObject.GetComponent<RectTransform>();
            inputRectTransform.SetParent(parent, false);

            Image inputBackground = inputObject.GetComponent<Image>();
            inputBackground.color = new Color(0.1f, 0.13f, 0.2f, 0.95f);

            LayoutElement layoutElement = inputObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = multiLine ? 86f : 34f;

            InputField inputField = inputObject.GetComponent<InputField>();
            inputField.lineType = multiLine
                ? InputField.LineType.MultiLineNewline
                : InputField.LineType.SingleLine;

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform textRectTransform = textObject.GetComponent<RectTransform>();
            textRectTransform.SetParent(inputRectTransform, false);
            textRectTransform.anchorMin = Vector2.zero;
            textRectTransform.anchorMax = Vector2.one;
            textRectTransform.offsetMin = new Vector2(10f, 6f);
            textRectTransform.offsetMax = new Vector2(-10f, -6f);

            Text textComponent = textObject.GetComponent<Text>();
            textComponent.font = font ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            textComponent.fontSize = 14;
            textComponent.alignment = TextAnchor.UpperLeft;
            textComponent.color = new Color(0.93f, 0.95f, 1f, 1f);
            textComponent.supportRichText = false;

            GameObject placeholderObject =
                new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform placeholderRectTransform = placeholderObject.GetComponent<RectTransform>();
            placeholderRectTransform.SetParent(inputRectTransform, false);
            placeholderRectTransform.anchorMin = Vector2.zero;
            placeholderRectTransform.anchorMax = Vector2.one;
            placeholderRectTransform.offsetMin = new Vector2(10f, 6f);
            placeholderRectTransform.offsetMax = new Vector2(-10f, -6f);

            Text placeholderText = placeholderObject.GetComponent<Text>();
            placeholderText.font = font ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            placeholderText.fontSize = 14;
            placeholderText.alignment = TextAnchor.UpperLeft;
            placeholderText.color = new Color(0.56f, 0.63f, 0.78f, 0.9f);
            placeholderText.text = placeholder ?? string.Empty;

            inputField.textComponent = textComponent;
            inputField.placeholder = placeholderText;
            inputField.text = value ?? string.Empty;
            inputField.onEndEdit.RemoveAllListeners();
            inputField.onEndEdit.AddListener(changedValue => onEndEdit?.Invoke(changedValue ?? string.Empty));
            return inputField;
        }

        private RectTransform CreateEditorButtonRow(RectTransform parent)
        {
            GameObject rowObject = new GameObject(
                "EditorButtonRow",
                typeof(RectTransform),
                typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            RectTransform rowRectTransform = rowObject.GetComponent<RectTransform>();
            rowRectTransform.SetParent(parent, false);

            HorizontalLayoutGroup rowLayoutGroup = rowObject.GetComponent<HorizontalLayoutGroup>();
            rowLayoutGroup.spacing = 8f;
            rowLayoutGroup.childAlignment = TextAnchor.MiddleLeft;
            rowLayoutGroup.childControlWidth = false;
            rowLayoutGroup.childControlHeight = true;
            rowLayoutGroup.childForceExpandWidth = false;
            rowLayoutGroup.childForceExpandHeight = false;

            LayoutElement layoutElement = rowObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = 34f;
            return rowRectTransform;
        }

        private Button CreateEditorButton(
            RectTransform parent,
            Font font,
            string label,
            Color backgroundColor,
            Action onClick)
        {
            GameObject buttonObject = new GameObject(
                "EditorButton",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            RectTransform buttonRectTransform = buttonObject.GetComponent<RectTransform>();
            buttonRectTransform.SetParent(parent, false);

            Image buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = backgroundColor;

            LayoutElement layoutElement = buttonObject.GetComponent<LayoutElement>();
            layoutElement.preferredWidth = 112f;
            layoutElement.preferredHeight = 32f;

            Button button = buttonObject.GetComponent<Button>();
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => onClick?.Invoke());

            GameObject labelObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform labelRectTransform = labelObject.GetComponent<RectTransform>();
            labelRectTransform.SetParent(buttonRectTransform, false);
            labelRectTransform.anchorMin = Vector2.zero;
            labelRectTransform.anchorMax = Vector2.one;
            labelRectTransform.offsetMin = Vector2.zero;
            labelRectTransform.offsetMax = Vector2.zero;

            Text labelText = labelObject.GetComponent<Text>();
            labelText.font = font ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            labelText.fontSize = 13;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.color = Color.white;
            labelText.supportRichText = false;
            labelText.text = label ?? string.Empty;
            return button;
        }

        private void SelectFeatureAssetFile(
            ExtensionFilter[] filters,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string dialogTitle)
        {
            if (assignStoredPath == null)
            {
                return;
            }

            string initialDirectory = GetInitialDirectoryForFeaturePicker(currentStoredPath);
            string[] selectedFiles = StandaloneFileBrowser.OpenFilePanel(dialogTitle, initialDirectory, filters, false);
            if (selectedFiles == null || selectedFiles.Length == 0 || string.IsNullOrWhiteSpace(selectedFiles[0]))
            {
                return;
            }

            assignStoredPath(NormalizeFeatureStoredAssetPath(ProjectLoader.CurrentProjectRootPath, selectedFiles[0]));
        }

        private string GetInitialDirectoryForFeaturePicker(string storedPath)
        {
            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            string resolvedPath = ResolveStoredAssetAbsolutePath(projectRootPath, storedPath);
            if (FileManager.Exists(resolvedPath))
            {
                return PathManager.NormalizePath(Path.GetDirectoryName(resolvedPath));
            }

            string projectAssetsDirectory = PathManager.GetProjectAssetsDirectoryByRoot(projectRootPath);
            if (DirectoryManager.Exists(projectAssetsDirectory))
            {
                return projectAssetsDirectory;
            }

            if (DirectoryManager.Exists(projectRootPath))
            {
                return projectRootPath;
            }

            return PathManager.ApplicationRootPath;
        }

        private string ResolveStoredAssetAbsolutePath(string projectRootPath, string storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath))
            {
                return string.Empty;
            }

            if (Path.IsPathRooted(storedPath))
            {
                return PathManager.NormalizePath(storedPath);
            }

            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                return PathManager.NormalizePath(storedPath);
            }

            return PathManager.Combine(projectRootPath, storedPath);
        }

        // 用途：功能项内联选择素材时统一规范路径，确保项目内素材优先写相对路径。
        private string NormalizeFeatureStoredAssetPath(string projectRootPath, string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmedPath = path.Trim();
            if (!Path.IsPathRooted(trimmedPath))
            {
                return trimmedPath.Replace('\\', '/');
            }

            string normalizedPath = PathManager.NormalizePath(trimmedPath);
            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                return normalizedPath;
            }

            return PathManager.IsPathUnderRoot(projectRootPath, normalizedPath)
                ? PathManager.GetRelativePath(projectRootPath, normalizedPath)
                : normalizedPath;
        }

        private bool TryPersistSelectedSceneConfig(string successMessage, bool refreshFeatureList)
        {
            if (selectedSceneEntry?.SceneConfig == null)
            {
                return false;
            }

            if (!sceneConfigPanel.TrySaveSceneConfig(
                    selectedSceneEntry.SceneFilePath,
                    selectedSceneEntry.SceneConfig,
                    out SceneConfig savedSceneConfig,
                    out string errorMessage))
            {
                ShowStatus(errorMessage, true);
                return false;
            }

            ApplySavedSceneConfigToSelectedEntry(savedSceneConfig);
            if (refreshFeatureList)
            {
                RefreshSceneFeatureList();
            }

            UpdateDetailState();
            ShowStatus(successMessage, logToConsole: false);
            return true;
        }
    }
}
