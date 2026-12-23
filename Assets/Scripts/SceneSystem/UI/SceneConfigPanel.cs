using System;
using System.Collections.Generic;
using SFB;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Core.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.ResourceManagement.UI;
namespace VisualNovelTool.Runtime.Scenes.UI
{
    public sealed partial class SceneConfigPanel : MonoBehaviour
    {
        // 背景资源统一限制为常见图片扩展，减少选择器中的无关文件。
        private static readonly ExtensionFilter[] BackgroundFilters =
        {
            new ExtensionFilter("图片文件", "png", "jpg", "jpeg", "bmp"),
            new ExtensionFilter("全部文件", "*")
        };
        // BGM 统一限制为常见音频扩展，便于创作者快速定位可用素材。
        private static readonly ExtensionFilter[] BgmFilters =
        {
            new ExtensionFilter("音频文件", "ogg", "wav", "mp3", "flac", "aac", "m4a"),
            new ExtensionFilter("全部文件", "*")
        };
        // 立绘与表情都属于图片素材，统一复用图片过滤器，保证选择体验一致。
        private static readonly ExtensionFilter[] PortraitFilters =
        {
            new ExtensionFilter("图片文件", "png", "jpg", "jpeg", "bmp"),
            new ExtensionFilter("全部文件", "*")
        };
        // 配置遮罩层直接来自场景内固定 UGUI，运行时只负责数据填充和显隐。
        private RectTransform overlayRoot;
        // 对话框根节点用于强制重建布局，避免切换不同场景时内容高度错位。
        private RectTransform dialogRoot;
        // 场景名称文本用于提示当前正在配置哪个场景，避免误改。
        private Text sceneNameText;
        private Button copySceneIdButton;
        // 弹层标题文本用于切换到功能选择器模式时提供清晰提示。
        private Text configTitleText;
        // 背景路径文本用于显示当前存储值，便于确认素材来源。
        private Text backgroundPathText;
        // BGM 路径文本用于显示当前存储值，便于确认音频来源。
        private Text bgmPathText;
        // 对白角色输入框用于记录该场景对白显示名。
        private InputField dialogueSpeakerInputField;
        // 对白内容输入框用于记录场景正文，是场景即对白单元的核心配置。
        private InputField dialogueContentInputField;
        // 立绘路径文本用于显示当前场景角色立绘资源。
        private Text portraitPathText;
        // 表情路径文本用于显示当前场景覆盖使用的表情资源。
        private Text expressionPathText;
        // 状态文本用于反馈文件选择和保存结果。
        private Text statusText;
        // 底部按钮容器和按钮引用用于控制保存、关闭等基础操作入口。
        private RectTransform configFooterButtonsRoot;
        private Button configCancelButton;
        private Button configSaveButton;
        // 转场选项容器承载固定模板按钮的克隆结果。
        private RectTransform transitionOptionsRoot;
        // 转场模板按钮固定存在于场景中，运行时只克隆它来展示内置转场。
        private Button transitionOptionButtonTemplate;
        private readonly List<TransitionButtonView> transitionButtonViews = new List<TransitionButtonView>();
        // 功能选项容器承载可选功能按钮的克隆结果。
        private RectTransform featureOptionsRoot;
        // 功能模板按钮固定存在于场景中，运行时只克隆它来显示可选功能。
        private Button featureOptionButtonTemplate;
        private readonly List<FeatureButtonView> featureButtonViews = new List<FeatureButtonView>();
        private Action<SceneConfig> saveSuccessCallback;
        private Action<string> saveFailedCallback;
        private SceneConfig pendingSceneConfig;
        private string pendingSceneFilePath;
        private string pendingProjectRootPath;
        private ResourceBrowserOverlayPanel resourceBrowserOverlayPanel;
        private bool initialized;
        public void Initialize()
        {
            if (initialized)
            {
                return;
            }
            CacheUiReferences();
            RegisterButtonEvents();
            BuildTransitionOptions();
            BuildFeatureOptions();
            EnsureCopySceneIdButton();
            Hide();
            initialized = true;
        }
        public void Show(SceneConfig sceneConfig, string sceneFilePath, Action<SceneConfig> onSaved,
            Action<string> onSaveFailed)
        {
            Initialize();
            if (sceneConfig == null)
            {
                onSaveFailed?.Invoke("场景配置不能为空。");
                return;
            }
            pendingSceneConfig = sceneConfig.Clone();
            pendingSceneConfig.transitionType =
                TransitionManager.NormalizeTransitionType(pendingSceneConfig.transitionType);
            NormalizeSceneFeatures(pendingSceneConfig);
            pendingSceneFilePath = PathManager.NormalizePath(sceneFilePath);
            pendingProjectRootPath = ResolveProjectRootPath(pendingSceneFilePath);
            saveSuccessCallback = onSaved;
            saveFailedCallback = onSaveFailed;
            overlayRoot.gameObject.SetActive(true);
            ApplyFeaturePickerOnlyMode();
            EnsureFeatureOptionsVisibleOnTop();
            UpdateTransitionButtonStyles();
            UpdateFeatureButtonStyles();
            RefreshView();
            SetStatus("已加载场景配置，请继续编辑或选择功能。");
        }
        /// <summary>
        /// 用途：关闭场景配置弹层并清理当前编辑上下文。
        /// 约束：只重置面板内状态，不影响外层场景列表和项目状态。
        /// 影响：再次打开同一弹层时会重新按最新配置刷新 UI。
        /// </summary>
        private void Hide()
        {
            if (overlayRoot != null)
            {
                overlayRoot.gameObject.SetActive(false);
            }
            pendingSceneConfig = null;
            pendingSceneFilePath = string.Empty;
            pendingProjectRootPath = string.Empty;
            saveSuccessCallback = null;
            saveFailedCallback = null;
        }
        // 用途：统一校验并保存场景配置，保证落盘前路径和功能列表都已规范化。
        public bool TrySaveSceneConfig(
            string sceneFilePath,
            SceneConfig sceneConfig,
            out SceneConfig savedSceneConfig,
            out string errorMessage)
        {
            savedSceneConfig = null;
            errorMessage = string.Empty;
            string normalizedSceneFilePath = PathManager.NormalizePath(sceneFilePath);
            if (string.IsNullOrWhiteSpace(normalizedSceneFilePath))
            {
                errorMessage = "场景配置校验失败。";
                return false;
            }
            if (sceneConfig == null)
            {
                errorMessage = "场景配置不能为空。";
                return false;
            }
            SceneConfig normalizedSceneConfig = sceneConfig.Clone();
            normalizedSceneConfig.sceneName = normalizedSceneConfig.sceneName?.Trim() ?? string.Empty;
            normalizedSceneConfig.transitionType =
                TransitionManager.NormalizeTransitionType(normalizedSceneConfig.transitionType);
            normalizedSceneConfig.dialogueSpeakerName =
                normalizedSceneConfig.dialogueSpeakerName?.Trim() ?? string.Empty;
            normalizedSceneConfig.dialogueContent = NormalizeDialogueContent(normalizedSceneConfig.dialogueContent);
            NormalizeSceneFeatures(normalizedSceneConfig);
            if (!normalizedSceneConfig.IsValid())
            {
                errorMessage = "场景配置路径不能为空。";
                return false;
            }
            string projectRootPath = ResolveProjectRootPath(normalizedSceneFilePath);
            normalizedSceneConfig.backgroundAssetPath =
                NormalizeStoredAssetPath(projectRootPath, normalizedSceneConfig.backgroundAssetPath);
            normalizedSceneConfig.bgmAssetPath =
                NormalizeStoredAssetPath(projectRootPath, normalizedSceneConfig.bgmAssetPath);
            normalizedSceneConfig.portraitAssetPath =
                NormalizeStoredAssetPath(projectRootPath, normalizedSceneConfig.portraitAssetPath);
            normalizedSceneConfig.expressionAssetPath =
                NormalizeStoredAssetPath(projectRootPath, normalizedSceneConfig.expressionAssetPath);
            normalizedSceneConfig.MarkUpdated();
            try
            {
                FileManager.WriteJson(normalizedSceneFilePath, normalizedSceneConfig);
                savedSceneConfig = normalizedSceneConfig;
                return true;
            }
            catch (Exception exception)
            {
                errorMessage = $"保存场景配置失败：{exception.Message}";
                return false;
            }
        }
        private void CacheUiReferences()
        {
            overlayRoot = RequireChild<RectTransform>("ProjectModalLayer/SceneConfigOverlay");
            dialogRoot = RequireChild<RectTransform>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog");
            sceneNameText =
                RequireChild<Text>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ConfigSceneNameText");
            configTitleText =
                RequireChild<Text>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ConfigTitleText");
            backgroundPathText =
                RequireChild<Text>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BackgroundPathText");
            bgmPathText = RequireChild<Text>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BgmPathText");
            dialogueSpeakerInputField =
                RequireChild<InputField>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/DialogueSpeakerInputField");
            dialogueContentInputField =
                RequireChild<InputField>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/DialogueContentInputField");
            portraitPathText =
                RequireChild<Text>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/PortraitPathText");
            expressionPathText =
                RequireChild<Text>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ExpressionPathText");
            statusText = RequireChild<Text>("ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ConfigStatusText");
            configFooterButtonsRoot =
                RequireChild<RectTransform>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ConfigFooterButtons");
            configCancelButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ConfigFooterButtons/ConfigCancelButton");
            configSaveButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ConfigFooterButtons/SaveSceneConfigButton");
            transitionOptionsRoot =
                RequireChild<RectTransform>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/TransitionOptionsRoot");
            transitionOptionButtonTemplate = RequireChild<Button>(
                "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/TransitionOptionsRoot/TransitionOptionButtonTemplate");
            featureOptionsRoot =
                RequireChild<RectTransform>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/FeatureOptionsRoot");
            featureOptionButtonTemplate = RequireChild<Button>(
                "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/FeatureOptionsRoot/FeatureOptionButtonTemplate");
            resourceBrowserOverlayPanel = GetComponent<ResourceBrowserOverlayPanel>();
        }
        private void RegisterButtonEvents()
        {
            Button selectBackgroundButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BackgroundButtonsRoot/SelectBackgroundButton");
            Button clearBackgroundButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BackgroundButtonsRoot/ClearBackgroundButton");
            Button selectBgmButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BgmButtonsRoot/SelectBgmButton");
            Button clearBgmButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BgmButtonsRoot/ClearBgmButton");
            Button selectPortraitButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/PortraitButtonsRoot/SelectPortraitButton");
            Button clearPortraitButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/PortraitButtonsRoot/ClearPortraitButton");
            Button selectExpressionButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ExpressionButtonsRoot/SelectExpressionButton");
            Button clearExpressionButton =
                RequireChild<Button>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ExpressionButtonsRoot/ClearExpressionButton");
            Button selectBackgroundFromLibraryButton = EnsureResourceLibraryButton(
                "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BackgroundButtonsRoot",
                "SelectBackgroundButton",
                "SelectBackgroundFromLibraryButton");
            Button selectBgmFromLibraryButton = EnsureResourceLibraryButton(
                "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/BgmButtonsRoot",
                "SelectBgmButton",
                "SelectBgmFromLibraryButton");
            Button selectPortraitFromLibraryButton = EnsureResourceLibraryButton(
                "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/PortraitButtonsRoot",
                "SelectPortraitButton",
                "SelectPortraitFromLibraryButton");
            Button selectExpressionFromLibraryButton = EnsureResourceLibraryButton(
                "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/ExpressionButtonsRoot",
                "SelectExpressionButton",
                "SelectExpressionFromLibraryButton");
            dialogueSpeakerInputField.onEndEdit.RemoveAllListeners();
            dialogueSpeakerInputField.onEndEdit.AddListener(HandleDialogueSpeakerChanged);
            dialogueContentInputField.onValueChanged.RemoveAllListeners();
            dialogueContentInputField.onValueChanged.AddListener(HandleDialogueContentChanged);
            selectBackgroundButton.onClick.RemoveAllListeners();
            selectBackgroundButton.onClick.AddListener(HandleSelectBackgroundClicked);
            selectBackgroundFromLibraryButton.onClick.RemoveAllListeners();
            selectBackgroundFromLibraryButton.onClick.AddListener(HandleSelectBackgroundFromLibraryClicked);
            clearBackgroundButton.onClick.RemoveAllListeners();
            clearBackgroundButton.onClick.AddListener(() => ClearAssetPath(isBackground: true));
            selectBgmButton.onClick.RemoveAllListeners();
            selectBgmButton.onClick.AddListener(HandleSelectBgmClicked);
            selectBgmFromLibraryButton.onClick.RemoveAllListeners();
            selectBgmFromLibraryButton.onClick.AddListener(HandleSelectBgmFromLibraryClicked);
            clearBgmButton.onClick.RemoveAllListeners();
            clearBgmButton.onClick.AddListener(() => ClearAssetPath(isBackground: false));
            selectPortraitButton.onClick.RemoveAllListeners();
            selectPortraitButton.onClick.AddListener(HandleSelectPortraitClicked);
            selectPortraitFromLibraryButton.onClick.RemoveAllListeners();
            selectPortraitFromLibraryButton.onClick.AddListener(HandleSelectPortraitFromLibraryClicked);
            clearPortraitButton.onClick.RemoveAllListeners();
            clearPortraitButton.onClick.AddListener(HandleClearPortraitClicked);
            selectExpressionButton.onClick.RemoveAllListeners();
            selectExpressionButton.onClick.AddListener(HandleSelectExpressionClicked);
            selectExpressionFromLibraryButton.onClick.RemoveAllListeners();
            selectExpressionFromLibraryButton.onClick.AddListener(HandleSelectExpressionFromLibraryClicked);
            clearExpressionButton.onClick.RemoveAllListeners();
            clearExpressionButton.onClick.AddListener(HandleClearExpressionClicked);
            configCancelButton.onClick.RemoveAllListeners();
            configCancelButton.onClick.AddListener(Hide);
            configSaveButton.onClick.RemoveAllListeners();
            configSaveButton.onClick.AddListener(HandleSaveClicked);
        }
        private void EnsureCopySceneIdButton()
        {
            if (copySceneIdButton != null || configCancelButton == null || configFooterButtonsRoot == null)
            {
                return;
            }
            copySceneIdButton = Instantiate(configCancelButton, configFooterButtonsRoot);
            copySceneIdButton.gameObject.name = "CopySceneIdButton";
            copySceneIdButton.gameObject.SetActive(true);
            copySceneIdButton.onClick.RemoveAllListeners();
            copySceneIdButton.onClick.AddListener(HandleCopySceneIdClicked);
            Text label = copySceneIdButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "复制ID";
                label.fontSize = 15;
            }
            copySceneIdButton.transform.SetSiblingIndex(0);
        }
        private void HandleCopySceneIdClicked()
        {
            if (pendingSceneConfig == null || string.IsNullOrWhiteSpace(pendingSceneConfig.sceneId))
            {
                SetStatus("当前场景没有可复制的 ID。", true);
                return;
            }
            GUIUtility.systemCopyBuffer = pendingSceneConfig.sceneId;
            SetStatus($"已复制场景 ID：{pendingSceneConfig.sceneId}", logToConsole: false);
        }
        // 用途：保留原文件选择按钮，同时补一个“资源库选择”按钮，避免改动现有布局结构。
        private Button EnsureResourceLibraryButton(string buttonsRootPath, string templateButtonName, string buttonName)
        {
            Button existingButton = TryRequireChild<Button>($"{buttonsRootPath}/{buttonName}");
            if (existingButton != null)
            {
                return existingButton;
            }
            RectTransform buttonsRoot = RequireChild<RectTransform>(buttonsRootPath);
            Button templateButton = RequireChild<Button>($"{buttonsRootPath}/{templateButtonName}");
            Button resourceLibraryButton = Instantiate(templateButton, buttonsRoot);
            resourceLibraryButton.gameObject.name = buttonName;
            resourceLibraryButton.gameObject.SetActive(true);
            resourceLibraryButton.transform.SetSiblingIndex(Mathf.Min(templateButton.transform.GetSiblingIndex() + 1,
                buttonsRoot.childCount - 1));
            Text label = resourceLibraryButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "资源库选择";
                label.fontSize = 15;
            }
            Image buttonImage = resourceLibraryButton.GetComponent<Image>();
            if (buttonImage != null)
            {
                buttonImage.color = new Color(0.18f, 0.56f, 0.48f, 1f);
            }
            return resourceLibraryButton;
        }
        private void BuildTransitionOptions()
        {
            for (int i = transitionOptionsRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = transitionOptionsRoot.GetChild(i);
                if (child == transitionOptionButtonTemplate.transform)
                {
                    continue;
                }
                Destroy(child.gameObject);
            }
            transitionButtonViews.Clear();
            transitionOptionButtonTemplate.gameObject.SetActive(false);
            IReadOnlyList<TransitionOption> transitionOptions = TransitionManager.GetBuiltInTransitions();
            for (int i = 0; i < transitionOptions.Count; i++)
            {
                TransitionOption option = transitionOptions[i];
                Button optionButton = Instantiate(transitionOptionButtonTemplate, transitionOptionsRoot);
                optionButton.gameObject.name = $"{option.transitionId}TransitionButton";
                optionButton.gameObject.SetActive(true);
                optionButton.onClick.RemoveAllListeners();
                optionButton.onClick.AddListener(() => SelectTransition(option.transitionId));
                Text label = optionButton.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = option.displayName;
                    label.fontSize = 16;
                }
                transitionButtonViews.Add(new TransitionButtonView
                {
                    Button = optionButton,
                    TransitionId = option.transitionId
                });
            }
        }
        // 功能按钮统一从功能管理器构建，保证编辑器选择项和运行时识别标识一致。
        private void BuildFeatureOptions()
        {
            for (int i = featureOptionsRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = featureOptionsRoot.GetChild(i);
                if (child == featureOptionButtonTemplate.transform)
                {
                    continue;
                }
                Destroy(child.gameObject);
            }
            featureButtonViews.Clear();
            featureOptionButtonTemplate.gameObject.SetActive(false);
            IReadOnlyList<SceneFeatureOption> featureOptions = SceneFeatureManager.GetBuiltInFeatures();
            for (int i = 0; i < featureOptions.Count; i++)
            {
                SceneFeatureOption option = featureOptions[i];
                if (!SceneFeatureManager.TryGetFeatureDefinition(option.featureId,
                        out SceneFeatureDefinition definition))
                {
                    continue;
                }
                Button optionButton = definition.CreateFeatureOptionButton(
                    featureOptionButtonTemplate,
                    featureOptionsRoot,
                    () => HandleAddSceneFeatureClicked(definition.FeatureId));
                if (optionButton == null)
                {
                    continue;
                }
                featureButtonViews.Add(new FeatureButtonView
                {
                    Button = optionButton,
                    FeatureId = option.featureId
                });
            }
        }
        // 功能按钮区固定前置到场景名下方，保证配置场景后首屏即可看到功能入口。
        private void EnsureFeatureOptionsVisibleOnTop()
        {
            if (sceneNameText == null || dialogRoot == null)
            {
                return;
            }
            Transform sceneNameEditorLabel = dialogRoot.Find("DialogueSpeakerLabelText");
            Transform sceneNameEditorInput = dialogRoot.Find("DialogueSpeakerInputField");
            Transform featurePickerLabel = dialogRoot.Find("FeaturePickerLabelText");
            Transform featureOptions = dialogRoot.Find("FeatureOptionsRoot");
            if (featurePickerLabel == null || featureOptions == null)
            {
                return;
            }
            int featureLabelIndex = sceneNameText.transform.GetSiblingIndex() + 1;
            if (sceneNameEditorLabel != null)
            {
                sceneNameEditorLabel.SetSiblingIndex(featureLabelIndex);
                featureLabelIndex++;
            }
            if (sceneNameEditorInput != null)
            {
                sceneNameEditorInput.SetSiblingIndex(featureLabelIndex);
                featureLabelIndex++;
            }
            featurePickerLabel.SetSiblingIndex(featureLabelIndex);
            featureOptions.SetSiblingIndex(featureLabelIndex + 1);
            LayoutRebuilder.ForceRebuildLayoutImmediate(dialogRoot);
        }
        // 配置弹层切到仅功能选择器模式时，隐藏旧表单区域，避免和右侧功能列表重复配置。
        private void ApplyFeaturePickerOnlyMode()
        {
            if (dialogRoot == null)
            {
                return;
            }
            // 用途：保留原文件选择按钮，同时补一个“资源库选择”按钮，避免改动现有布局结构。
            SetDialogChildActive("BackgroundLabelText", false);
            SetDialogChildActive("BackgroundPathText", false);
            SetDialogChildActive("BackgroundButtonsRoot", false);
            SetDialogChildActive("BgmLabelText", false);
            SetDialogChildActive("BgmPathText", false);
            SetDialogChildActive("BgmButtonsRoot", false);
            SetDialogChildActive("TransitionLabelText", false);
            SetDialogChildActive("TransitionOptionsRoot", false);
            SetDialogChildActive("DialogueSpeakerLabelText", true);
            SetDialogChildActive("DialogueSpeakerInputField", true);
            SetDialogChildActive("DialogueContentLabelText", false);
            SetDialogChildActive("DialogueContentInputField", false);
            SetDialogChildActive("PortraitLabelText", false);
            SetDialogChildActive("PortraitPathText", false);
            SetDialogChildActive("PortraitButtonsRoot", false);
            SetDialogChildActive("ExpressionLabelText", false);
            SetDialogChildActive("ExpressionPathText", false);
            SetDialogChildActive("ExpressionButtonsRoot", false);
            SetDialogChildActive("ConfigTitleText", true);
            SetDialogChildActive("ConfigSceneNameText", true);
            SetDialogChildActive("FeaturePickerLabelText", true);
            SetDialogChildActive("FeatureOptionsRoot", true);
            SetDialogChildActive("ConfigStatusText", true);
            SetDialogChildActive("ConfigFooterButtons", true);
            if (configTitleText != null)
            {
                configTitleText.text = "配置场景";
            }
            Text sceneNameLabelText =
                TryRequireChild<Text>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/DialogueSpeakerLabelText");
            if (sceneNameLabelText != null)
            {
                sceneNameLabelText.text = "场景名";
            }
            if (dialogueSpeakerInputField != null)
            {
                Text placeholderText = dialogueSpeakerInputField.placeholder as Text;
                if (placeholderText != null)
                {
                    placeholderText.text = "请输入场景名称";
                }
            }
            if (configSaveButton != null)
            {
                configSaveButton.gameObject.SetActive(true);
            }
            if (configCancelButton != null)
            {
                configCancelButton.gameObject.SetActive(true);
            }
            ConfigureSceneNameEditorLayout();
            ConfigureFooterButtonsForFeatureMode();
            if (configFooterButtonsRoot != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(configFooterButtonsRoot);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(dialogRoot);
        }
        // 添加功能后立即持久化，避免后续切换列表时丢失新加入的功能配置。
        private void SetDialogChildActive(string childName, bool active)
        {
            Transform child = dialogRoot.Find(childName);
            if (child == null)
            {
                return;
            }
            child.gameObject.SetActive(active);
        }
        private void RefreshView()
        {
            if (pendingSceneConfig == null)
            {
                return;
            }
            sceneNameText.text = $"场景：{pendingSceneConfig.sceneName}\nID: {pendingSceneConfig.sceneId}";
            if (copySceneIdButton != null)
            {
                copySceneIdButton.interactable = !string.IsNullOrWhiteSpace(pendingSceneConfig.sceneId);
            }
            backgroundPathText.text = GetDisplayValue(pendingSceneConfig.backgroundAssetPath);
            bgmPathText.text = GetDisplayValue(pendingSceneConfig.bgmAssetPath);
            portraitPathText.text = GetDisplayValue(pendingSceneConfig.portraitAssetPath);
            expressionPathText.text = GetDisplayValue(pendingSceneConfig.expressionAssetPath);
            dialogueSpeakerInputField.text = pendingSceneConfig.sceneName ?? string.Empty;
            dialogueContentInputField.text = pendingSceneConfig.dialogueContent ?? string.Empty;
            ConfigureSceneNameEditorLayout();
            UpdateTransitionButtonStyles();
            UpdateFeatureButtonStyles();
            LayoutRebuilder.ForceRebuildLayoutImmediate(dialogRoot);
        }
        /// <summary>
        /// 用途：保留原文件选择按钮，同时补一个“资源库选择”按钮，避免改动现有布局结构。
        /// 约束：只调整现有固定 UGUI 节点的文本和布局参数，不新增平行输入控件。
        /// 影响：避免标题和输入框在不同场景内容长度下产生跳变。
        /// </summary>
        private void ConfigureSceneNameEditorLayout()
        {
            if (dialogRoot == null)
            {
                return;
            }
            Text sceneNameLabelText =
                TryRequireChild<Text>(
                    "ProjectModalLayer/SceneConfigOverlay/SceneConfigDialog/DialogueSpeakerLabelText");
            if (sceneNameLabelText != null)
            {
                sceneNameLabelText.text = "场景名";
                sceneNameLabelText.fontSize = 20;
                sceneNameLabelText.alignment = TextAnchor.MiddleLeft;
            }
            if (dialogueSpeakerInputField != null)
            {
                if (dialogueSpeakerInputField.textComponent != null)
                {
                    dialogueSpeakerInputField.textComponent.fontSize = 18;
                }
                Text placeholderText = dialogueSpeakerInputField.placeholder as Text;
                if (placeholderText != null)
                {
                    placeholderText.text = "请输入场景名称";
                    placeholderText.fontSize = 16;
                }
                LayoutElement inputLayoutElement = dialogueSpeakerInputField.GetComponent<LayoutElement>()
                                                   ?? dialogueSpeakerInputField.gameObject
                                                       .AddComponent<LayoutElement>();
                inputLayoutElement.minHeight = 46f;
                inputLayoutElement.preferredHeight = 46f;
                inputLayoutElement.flexibleWidth = 1f;
            }
        }
        /// <summary>
        /// 用途：统一底部按钮顺序和中文标签，保证“复制ID / 保存 / 关闭”布局稳定。
        /// 约束：只调整既有按钮文本和 sibling 顺序，不新增额外容器。
        /// 影响：预览和配置切换后底部按钮不会乱序。
        /// </summary>
        private void ConfigureFooterButtonsForFeatureMode()
        {
            if (configFooterButtonsRoot == null)
            {
                return;
            }
            Text saveLabel = configSaveButton != null ? configSaveButton.GetComponentInChildren<Text>(true) : null;
            if (saveLabel != null)
            {
                saveLabel.text = "保存";
                saveLabel.fontSize = 15;
            }
            Text cancelLabel = configCancelButton != null
                ? configCancelButton.GetComponentInChildren<Text>(true)
                : null;
            if (cancelLabel != null)
            {
                cancelLabel.text = "关闭";
                cancelLabel.fontSize = 15;
            }
            if (copySceneIdButton != null)
            {
                copySceneIdButton.transform.SetSiblingIndex(0);
            }
            if (configSaveButton != null)
            {
                configSaveButton.transform.SetSiblingIndex(1);
            }
            if (configCancelButton != null)
            {
                configCancelButton.transform.SetSiblingIndex(2);
            }
        }
        private void SelectTransition(string transitionId)
        {
            if (pendingSceneConfig == null)
            {
                return;
            }
            pendingSceneConfig.transitionType = TransitionManager.NormalizeTransitionType(transitionId);
            UpdateTransitionButtonStyles();
            SetStatus($"已选择转场：{TransitionManager.GetDisplayName(pendingSceneConfig.transitionType)}");
        }
        private void UpdateTransitionButtonStyles()
        {
            string selectedTransitionId = pendingSceneConfig != null
                ? TransitionManager.NormalizeTransitionType(pendingSceneConfig.transitionType)
                : string.Empty;
            for (int i = 0; i < transitionButtonViews.Count; i++)
            {
                bool isSelected = string.Equals(
                    transitionButtonViews[i].TransitionId,
                    selectedTransitionId,
                    StringComparison.OrdinalIgnoreCase);
                Image background = transitionButtonViews[i].Button.GetComponent<Image>();
                if (background != null)
                {
                    background.color = isSelected
                        ? UIStyles.ButtonSelected
                        : UIStyles.ButtonDefault;
                }
            }
        }
        // 功能按钮选中态用于提示该功能已加入当前场景执行列表，避免重复添加。
        private void UpdateFeatureButtonStyles()
        {
            HashSet<string> selectedFeatureIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (pendingSceneConfig != null && pendingSceneConfig.sceneFeatures != null)
            {
                for (int i = 0; i < pendingSceneConfig.sceneFeatures.Count; i++)
                {
                    SceneFeatureConfig featureConfig = pendingSceneConfig.sceneFeatures[i];
                    if (featureConfig == null)
                    {
                        continue;
                    }
                    string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
                    if (!string.IsNullOrWhiteSpace(normalizedFeatureId))
                    {
                        selectedFeatureIds.Add(normalizedFeatureId);
                    }
                }
            }
            for (int i = 0; i < featureButtonViews.Count; i++)
            {
                bool isSelected = selectedFeatureIds.Contains(featureButtonViews[i].FeatureId);
                Image background = featureButtonViews[i].Button.GetComponent<Image>();
                if (background != null)
                {
                    background.color = isSelected
                        ? UIStyles.ButtonSelected
                        : UIStyles.ButtonDefault;
                }
            }
        }
        private void HandleAddSceneFeatureClicked(string featureId)
        {
            if (pendingSceneConfig == null)
            {
                return;
            }
            pendingSceneConfig.sceneFeatures ??= new List<SceneFeatureConfig>();
            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureId);
            if (string.IsNullOrWhiteSpace(normalizedFeatureId))
            {
                SetStatus("未识别的场景功能。", true);
                return;
            }
            for (int i = 0; i < pendingSceneConfig.sceneFeatures.Count; i++)
            {
                SceneFeatureConfig featureConfig = pendingSceneConfig.sceneFeatures[i];
                if (featureConfig == null)
                {
                    continue;
                }
                if (string.Equals(
                        SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId),
                        normalizedFeatureId,
                        StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus($"功能已存在：{SceneFeatureManager.GetDisplayName(normalizedFeatureId)}");
                    return;
                }
            }
            if (!SceneFeatureManager.TryCreateFeatureConfig(normalizedFeatureId,
                    out SceneFeatureConfig createdFeatureConfig))
            {
                SetStatus("未识别的场景功能。", true);
                return;
            }
            pendingSceneConfig.sceneFeatures.Add(createdFeatureConfig);
            // 添加功能后立即持久化，避免后续切换列表时丢失新加入的功能配置。
            if (!TryPersistPendingFeatureSelection(out SceneConfig savedSceneConfig, out string persistErrorMessage))
            {
                SetStatus(persistErrorMessage, true);
                saveFailedCallback?.Invoke(persistErrorMessage);
                return;
            }
            pendingSceneConfig = savedSceneConfig.Clone();
            NormalizeSceneFeatures(pendingSceneConfig);
            UpdateFeatureButtonStyles();
            saveSuccessCallback?.Invoke(savedSceneConfig);
            SetStatus($"已添加功能：{SceneFeatureManager.GetDisplayName(normalizedFeatureId)}");
        }
        // 用途：把当前待保存的功能选择即时落盘，避免仅停留在内存态。
        private bool TryPersistPendingFeatureSelection(out SceneConfig savedSceneConfig, out string errorMessage)
        {
            savedSceneConfig = null;
            errorMessage = string.Empty;
            if (pendingSceneConfig == null)
            {
                errorMessage = "当前没有可保存的场景配置。";
                return false;
            }
            if (!TrySaveSceneConfig(pendingSceneFilePath, pendingSceneConfig, out savedSceneConfig, out errorMessage))
            {
                return false;
            }
            return true;
        }
        // 资源文件选择与清空逻辑已拆分到 partial 文件，降低主面板脚本长度和交互耦合度。
        private void HandleDialogueSpeakerChanged(string dialogueSpeakerName)
        {
            if (pendingSceneConfig == null)
            {
                return;
            }
            pendingSceneConfig.sceneName = dialogueSpeakerName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(pendingSceneConfig.sceneName))
            {
                SetStatus("场景名称不能为空。", true);
                return;
            }
            if (string.IsNullOrWhiteSpace(pendingSceneFilePath))
            {
                RefreshView();
                return;
            }
            if (!TrySaveSceneConfig(pendingSceneFilePath, pendingSceneConfig, out SceneConfig savedSceneConfig,
                    out string errorMessage))
            {
                SetStatus(errorMessage, true);
                saveFailedCallback?.Invoke(errorMessage);
                return;
            }
            pendingSceneConfig = savedSceneConfig.Clone();
            saveSuccessCallback?.Invoke(savedSceneConfig);
            RefreshView();
            SetStatus($"已更新场景名称：{savedSceneConfig.sceneName}");
        }
        private void HandleDialogueContentChanged(string dialogueContent)
        {
            if (pendingSceneConfig == null)
            {
                return;
            }
            pendingSceneConfig.dialogueContent = dialogueContent ?? string.Empty;
        }
        private void HandleSaveClicked()
        {
            // 保存前最后同步输入框内容，避免仍处于编辑态时最后字符未写回配置对象。
            SyncDialogueInputsToConfig();
            if (!TrySaveSceneConfig(pendingSceneFilePath, pendingSceneConfig, out SceneConfig savedSceneConfig,
                    out string errorMessage))
            {
                SetStatus(errorMessage, true);
                saveFailedCallback?.Invoke(errorMessage);
                return;
            }
            saveSuccessCallback?.Invoke(savedSceneConfig);
            Hide();
        }
        private void SyncDialogueInputsToConfig()
        {
            if (pendingSceneConfig == null)
            {
                return;
            }
            pendingSceneConfig.sceneName = dialogueSpeakerInputField != null
                ? dialogueSpeakerInputField.text?.Trim() ?? string.Empty
                : pendingSceneConfig.sceneName;
            pendingSceneConfig.dialogueContent = dialogueContentInputField != null
                ? dialogueContentInputField.text
                : pendingSceneConfig.dialogueContent;
        }
        // 资源库选择与路径规范化逻辑已拆分到 partial 文件，避免主面板同时承担过多资源访问细节。
        private string NormalizeDialogueContent(string dialogueContent)
        {
            if (string.IsNullOrWhiteSpace(dialogueContent))
            {
                return string.Empty;
            }
            // 对白文本统一换行符为 \n，避免跨平台编辑后产生多种换行格式。
            return dialogueContent
                .Replace("\r\n", "\n")
                .Replace("\r", "\n")
                .Trim();
        }
        // 功能列表规范化会去掉空值和重复项，并统一成功能标识，保证执行顺序稳定可预测。
        private void NormalizeSceneFeatures(SceneConfig sceneConfig)
        {
            if (sceneConfig == null)
            {
                return;
            }
            sceneConfig.sceneFeatures ??= new List<SceneFeatureConfig>();
            List<SceneFeatureConfig> normalizedFeatures = new List<SceneFeatureConfig>();
            HashSet<string> featureIdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sceneConfig.sceneFeatures.Count; i++)
            {
                SceneFeatureConfig featureConfig = sceneConfig.sceneFeatures[i];
                if (featureConfig == null)
                {
                    continue;
                }
                string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
                if (string.IsNullOrWhiteSpace(normalizedFeatureId))
                {
                    continue;
                }
                if (!featureIdSet.Add(normalizedFeatureId))
                {
                    continue;
                }
                // 规范化时保留完整功能配置，避免参数、执行阶段和顺序在去重过程中丢失。
                SceneFeatureConfig normalizedFeatureConfig = featureConfig.Clone();
                normalizedFeatureConfig.featureId = normalizedFeatureId;
                // 用途：保存前把顺序字段回写成当前列表索引，避免旧数据继续保留按 executionPhase 派生出的顺序值。
                // 影响：重新保存后的 JSON 会与创作者看到的功能列表顺序保持一致。
                normalizedFeatureConfig.executionOrder = normalizedFeatures.Count;
                normalizedFeatures.Add(normalizedFeatureConfig);
            }
            sceneConfig.sceneFeatures = normalizedFeatures;
        }
        private string GetDisplayValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "未设置" : value;
        }
        private void SetStatus(string message, bool isError = false, bool logToConsole = true)
        {
            if (statusText == null)
            {
                return;
            }
            statusText.color = isError
                ? UIStyles.StatusError
                : UIStyles.StatusInfo;
            statusText.text = message;
            if (!logToConsole)
            {
                return;
            }
        }
        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"未找到场景配置节点：{path}");
            }
            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"节点缺少组件 {typeof(T).Name}：{path}");
            }
            return component;
        }
        private T TryRequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                return null;
            }
            return target.GetComponent<T>();
        }
        private sealed class TransitionButtonView
        {
            public Button Button;
            public string TransitionId;
        }
        private sealed class FeatureButtonView
        {
            public Button Button;
            public string FeatureId;
        }
    }
}
