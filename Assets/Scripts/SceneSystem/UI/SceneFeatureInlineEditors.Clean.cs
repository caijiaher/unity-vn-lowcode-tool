using System;
using System.Collections.Generic;
using SFB;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.ResourceManagement;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    internal interface ISceneFeatureInlineEditor
    {
        string FeatureId { get; }

        void Build(SceneFeatureInlineEditorContext context);
    }

    /// <summary>
    /// 功能内联编辑上下文。
    /// 用途：把场景配置、持久化能力和 UI 构建委托集中传给功能定义，避免定义类直接依赖 SceneListPanel。
    /// </summary>
    internal sealed class SceneFeatureInlineEditorContext
    {
        private readonly Func<string, bool, bool> persistAction;
        private readonly Action<ExtensionFilter[], string, Action<string>, string> selectAssetFileAction;
        private readonly Action<ResourceType, string, Action<string>, string> selectResourceAction;
        private readonly Func<RectTransform, Font, string, int, Color, Text> createTextAction;
        private readonly Func<RectTransform, Font, string, string, bool, Action<string>, InputField> createInputAction;
        private readonly Func<RectTransform, RectTransform> createButtonRowAction;
        private readonly Func<RectTransform, Font, string, Color, Action, Button> createButtonAction;
        private readonly Func<string, string> displayValueAction;
        private readonly Action<string, bool> reportStatusAction;

        public SceneFeatureInlineEditorContext(
            RectTransform editorRoot,
            Font editorFont,
            SceneConfig sceneConfig,
            SceneFeatureConfig featureConfig,
            Func<string, bool, bool> persistAction,
            Action<ExtensionFilter[], string, Action<string>, string> selectAssetFileAction,
            Action<ResourceType, string, Action<string>, string> selectResourceAction,
            Func<RectTransform, Font, string, int, Color, Text> createTextAction,
            Func<RectTransform, Font, string, string, bool, Action<string>, InputField> createInputAction,
            Func<RectTransform, RectTransform> createButtonRowAction,
            Func<RectTransform, Font, string, Color, Action, Button> createButtonAction,
            Func<string, string> displayValueAction,
            Action<string, bool> reportStatusAction)
        {
            EditorRoot = editorRoot;
            EditorFont = editorFont;
            SceneConfig = sceneConfig;
            FeatureConfig = featureConfig;
            this.persistAction = persistAction;
            this.selectAssetFileAction = selectAssetFileAction;
            this.selectResourceAction = selectResourceAction;
            this.createTextAction = createTextAction;
            this.createInputAction = createInputAction;
            this.createButtonRowAction = createButtonRowAction;
            this.createButtonAction = createButtonAction;
            this.displayValueAction = displayValueAction;
            this.reportStatusAction = reportStatusAction;
        }

        public RectTransform EditorRoot { get; }

        public Font EditorFont { get; }

        public SceneConfig SceneConfig { get; }

        public SceneFeatureConfig FeatureConfig { get; }

        public bool Persist(string successMessage, bool refreshFeatureList)
        {
            return persistAction != null && persistAction.Invoke(successMessage, refreshFeatureList);
        }

        public void SelectAssetFile(
            ExtensionFilter[] filters,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string dialogTitle)
        {
            selectAssetFileAction?.Invoke(filters, currentStoredPath, assignStoredPath, dialogTitle);
        }

        public void SelectResourceFromLibrary(
            ResourceType resourceType,
            string currentStoredPath,
            Action<string> assignStoredPath,
            string dialogTitle)
        {
            selectResourceAction?.Invoke(resourceType, currentStoredPath, assignStoredPath, dialogTitle);
        }

        public Text CreateText(string text, int fontSize, Color color)
        {
            return createTextAction(EditorRoot, EditorFont, text, fontSize, color);
        }

        public InputField CreateInputField(string placeholder, string value, bool multiLine, Action<string> onEndEdit)
        {
            return createInputAction(EditorRoot, EditorFont, placeholder, value, multiLine, onEndEdit);
        }

        public RectTransform CreateButtonRow()
        {
            return createButtonRowAction(EditorRoot);
        }

        public Button CreateButton(RectTransform parent, string label, Color backgroundColor, Action onClick)
        {
            return createButtonAction(parent, EditorFont, label, backgroundColor, onClick);
        }

        public string GetDisplayValue(string value)
        {
            return displayValueAction != null ? displayValueAction.Invoke(value) : (value ?? string.Empty);
        }

        public void ReportStatus(string message, bool isError = false)
        {
            reportStatusAction?.Invoke(message, isError);
        }
    }

    /// <summary>
    /// 功能定义基类。
    /// 用途：统一描述功能标识、显示文案、默认配置和 UI prefab 入口。
    /// </summary>
    internal abstract class SceneFeatureDefinition : ISceneFeatureInlineEditor
    {
        public abstract string FeatureId { get; }

        public abstract string DisplayName { get; }

        public abstract string Description { get; }

        public abstract FeatureExecutionPhase ExecutionPhase { get; }

        protected abstract string FeatureOptionPrefabPath { get; }

        protected abstract string FeatureItemPrefabPath { get; }

        public virtual SceneFeatureConfig CreateDefaultConfig()
        {
            SceneFeatureConfig featureConfig = new SceneFeatureConfig
            {
                featureId = FeatureId,
                executionPhase = ExecutionPhase,
                // 用途：新建功能先使用中性默认值，最终顺序统一在保存时按列表索引归一化。
                executionOrder = 0
            };

            SceneFeatureParametersBase parameters = CreateDefaultParameters();
            if (parameters != null)
            {
                featureConfig.SetParameters(parameters);
            }

            return featureConfig;
        }

        public Button CreateFeatureOptionButton(Button templateButton, RectTransform parent, Action onSelected)
        {
            Button optionButton = CreateButtonInstance(FeatureOptionPrefabPath, templateButton, parent, $"{FeatureId}FeatureOptionButton");
            ConfigureButtonLabel(optionButton, DisplayName, 16);
            optionButton.onClick.RemoveAllListeners();
            optionButton.onClick.AddListener(() => onSelected?.Invoke());
            optionButton.gameObject.SetActive(true);
            return optionButton;
        }

        public Button CreateFeatureItemButton(RectTransform parent, int index)
        {
            Button itemButton = CreateButtonInstance(FeatureItemPrefabPath, null, parent, $"{FeatureId}SceneFeatureItem");
            itemButton.gameObject.SetActive(true);
            itemButton.transition = Selectable.Transition.None;

            LayoutElement layoutElement = itemButton.GetComponent<LayoutElement>();
            if (layoutElement == null)
            {
                layoutElement = itemButton.gameObject.AddComponent<LayoutElement>();
            }

            layoutElement.preferredHeight = 116f;
            layoutElement.minHeight = 116f;

            Text label = itemButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                // 用途：功能项标题固定贴近列表项左上侧，给下方内联编辑区域留出稳定空间，避免标题漂到中部影响可读性。
                label.alignment = TextAnchor.UpperLeft;
                label.text = $"{index + 1}. {DisplayName}";
                label.fontSize = 16;
                label.supportRichText = false;

                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(14f, 12f);
                labelRect.offsetMax = new Vector2(-14f, -12f);
            }

            return itemButton;
        }

        protected virtual SceneFeatureParametersBase CreateDefaultParameters()
        {
            return null;
        }

        public abstract void Build(SceneFeatureInlineEditorContext context);

        private static Button CreateButtonInstance(string resourcePath, Button templateButton, RectTransform parent, string objectName)
        {
            Button buttonPrefab = !string.IsNullOrWhiteSpace(resourcePath)
                ? Resources.Load<Button>(resourcePath)
                : null;

            Button button = null;
            if (buttonPrefab != null)
            {
                button = UnityEngine.Object.Instantiate(buttonPrefab, parent);
            }
            else if (templateButton != null)
            {
                button = UnityEngine.Object.Instantiate(templateButton, parent);
            }

            if (button == null)
            {
                button = CreateFallbackButton(parent);
            }

            button.gameObject.name = objectName;
            return button;
        }

        private static Button CreateFallbackButton(RectTransform parent)
        {
            GameObject buttonObject = new GameObject(
                "FeatureButton",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            RectTransform rectTransform = buttonObject.GetComponent<RectTransform>();
            rectTransform.SetParent(parent, false);

            Image background = buttonObject.GetComponent<Image>();
            background.color = new Color(0.17f, 0.22f, 0.31f, 0.96f);

            LayoutElement layoutElement = buttonObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = 48f;

            GameObject labelObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.SetParent(rectTransform, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(12f, 8f);
            labelRect.offsetMax = new Vector2(-12f, -8f);

            Text label = labelObject.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            label.color = Color.white;
            label.alignment = TextAnchor.MiddleLeft;
            label.supportRichText = false;

            return buttonObject.GetComponent<Button>();
        }

        private static void ConfigureButtonLabel(Button button, string label, int fontSize)
        {
            if (button == null)
            {
                return;
            }

            Text text = button.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.text = label;
                text.fontSize = fontSize;
            }
        }
    }

    internal abstract class AssetPathSceneFeatureDefinition : SceneFeatureDefinition
    {
        private readonly ExtensionFilter[] filters;
        private readonly ResourceType resourceType;

        protected AssetPathSceneFeatureDefinition(ExtensionFilter[] filters, ResourceType resourceType)
        {
            this.filters = filters;
            this.resourceType = resourceType;
        }

        protected abstract string GetStoredPath(SceneConfig sceneConfig);

        protected abstract void SetStoredPath(SceneConfig sceneConfig, string storedPath);

        protected abstract string FileDialogTitle { get; }

        protected abstract string LibraryDialogTitle { get; }

        protected abstract string UpdatedMessage { get; }

        protected abstract string LibraryUpdatedMessage { get; }

        protected abstract string ClearedMessage { get; }

        public override void Build(SceneFeatureInlineEditorContext context)
        {
            string currentPath = GetStoredPath(context.SceneConfig);
            context.CreateText($"{DisplayName}: {context.GetDisplayValue(currentPath)}", 13, new Color(0.86f, 0.9f, 0.98f, 1f));

            RectTransform row = context.CreateButtonRow();
            context.CreateButton(row, "选择文件", new Color(0.22f, 0.43f, 0.61f, 1f), () =>
            {
                context.SelectAssetFile(filters, currentPath, storedPath =>
                {
                    SetStoredPath(context.SceneConfig, storedPath ?? string.Empty);
                    context.Persist(UpdatedMessage, refreshFeatureList: true);
                }, FileDialogTitle);
            });

            context.CreateButton(row, "资源库选择", new Color(0.18f, 0.56f, 0.48f, 1f), () =>
            {
                context.SelectResourceFromLibrary(resourceType, currentPath, storedPath =>
                {
                    SetStoredPath(context.SceneConfig, storedPath ?? string.Empty);
                    context.Persist(LibraryUpdatedMessage, refreshFeatureList: true);
                }, LibraryDialogTitle);
            });

            context.CreateButton(row, "清空", new Color(0.63f, 0.27f, 0.27f, 1f), () =>
            {
                SetStoredPath(context.SceneConfig, string.Empty);
                context.Persist(ClearedMessage, refreshFeatureList: true);
            });
        }
    }

    internal sealed class DialogueSceneFeatureDefinition : SceneFeatureDefinition
    {
        public override string FeatureId => "Dialogue";
        public override string DisplayName => "对白";
        public override string Description => "显示当前场景的对白内容。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Display;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/DialogueFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/DialogueSceneFeatureItem";

        public override void Build(SceneFeatureInlineEditorContext context)
        {
            context.CreateText("说话角色", 13, new Color(0.8f, 0.88f, 0.98f, 1f));
            InputField speakerInputField = context.CreateInputField("输入说话角色", context.SceneConfig.dialogueSpeakerName, false, value =>
            {
                context.SceneConfig.dialogueSpeakerName = value?.Trim() ?? string.Empty;
                context.Persist("说话角色已更新。", refreshFeatureList: false);
            });
            AttachRealtimeSceneFieldSync(speakerInputField, value =>
            {
                context.SceneConfig.dialogueSpeakerName = value?.Trim() ?? string.Empty;
            });

            context.CreateText("对白内容", 13, new Color(0.8f, 0.88f, 0.98f, 1f));
            InputField dialogueContentInputField = context.CreateInputField("输入对白内容", context.SceneConfig.dialogueContent, true, value =>
            {
                context.SceneConfig.dialogueContent = value ?? string.Empty;
                context.Persist("对白内容已更新。", refreshFeatureList: false);
            });
            AttachRealtimeSceneFieldSync(dialogueContentInputField, value =>
            {
                context.SceneConfig.dialogueContent = value ?? string.Empty;
            });
        }

        /// <summary>
        /// 用途：在输入框编辑过程中实时把内容同步回当前场景配置对象，避免创作者切换场景或刷新列表时，尚未触发 `onEndEdit` 的文本先丢在输入框里。
        /// 约束：这里只做内存中的模型同步，不直接触发落盘；真正持久化仍由 `onEndEdit` 回调负责。
        /// 影响：对白功能的“说话角色”和“对白内容”在切换场景前就会先写回 `SceneConfig`，减少首次编辑后立即切场景导致内容清空的问题。
        /// </summary>
        private static void AttachRealtimeSceneFieldSync(InputField inputField, Action<string> assignValue)
        {
            if (inputField == null || assignValue == null)
            {
                return;
            }

            inputField.onValueChanged.AddListener(changedValue => assignValue.Invoke(changedValue ?? string.Empty));
        }
    }

    internal sealed class BackgroundSceneFeatureDefinition : AssetPathSceneFeatureDefinition
    {
        public BackgroundSceneFeatureDefinition(ExtensionFilter[] imageFilters)
            : base(imageFilters, ResourceType.Image)
        {
        }

        public override string FeatureId => "Background";
        public override string DisplayName => "背景";
        public override string Description => "切换当前场景的背景图。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Preparation;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/BackgroundFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BackgroundSceneFeatureItem";
        protected override string FileDialogTitle => "选择背景文件";
        protected override string LibraryDialogTitle => "从资源库选择背景";
        protected override string UpdatedMessage => "背景已更新。";
        protected override string LibraryUpdatedMessage => "背景已从资源库更新。";
        protected override string ClearedMessage => "背景已清空。";

        protected override string GetStoredPath(SceneConfig sceneConfig) => sceneConfig.backgroundAssetPath;

        protected override void SetStoredPath(SceneConfig sceneConfig, string storedPath)
        {
            sceneConfig.backgroundAssetPath = storedPath ?? string.Empty;
        }
    }

    internal sealed class PortraitSceneFeatureDefinition : AssetPathSceneFeatureDefinition
    {
        public PortraitSceneFeatureDefinition(ExtensionFilter[] imageFilters)
            : base(imageFilters, ResourceType.Image)
        {
        }

        public override string FeatureId => "Portrait";
        public override string DisplayName => "立绘";
        public override string Description => "切换当前场景的立绘。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Display;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/PortraitFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/PortraitSceneFeatureItem";
        protected override string FileDialogTitle => "选择立绘文件";
        protected override string LibraryDialogTitle => "从资源库选择立绘";
        protected override string UpdatedMessage => "立绘已更新。";
        protected override string LibraryUpdatedMessage => "立绘已从资源库更新。";
        protected override string ClearedMessage => "立绘已清空。";

        protected override string GetStoredPath(SceneConfig sceneConfig) => sceneConfig.portraitAssetPath;

        protected override void SetStoredPath(SceneConfig sceneConfig, string storedPath)
        {
            sceneConfig.portraitAssetPath = storedPath ?? string.Empty;
        }
    }

    internal sealed class BgmSceneFeatureDefinition : AssetPathSceneFeatureDefinition
    {
        public BgmSceneFeatureDefinition(ExtensionFilter[] audioFilters)
            : base(audioFilters, ResourceType.Audio)
        {
        }

        public override string FeatureId => "Bgm";
        public override string DisplayName => "背景音乐";
        public override string Description => "播放当前场景的背景音乐。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Preparation;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/BgmFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BgmSceneFeatureItem";
        protected override string FileDialogTitle => "选择背景音乐文件";
        protected override string LibraryDialogTitle => "从资源库选择背景音乐";
        protected override string UpdatedMessage => "背景音乐已更新。";
        protected override string LibraryUpdatedMessage => "背景音乐已从资源库更新。";
        protected override string ClearedMessage => "背景音乐已清空。";

        protected override string GetStoredPath(SceneConfig sceneConfig) => sceneConfig.bgmAssetPath;

        protected override void SetStoredPath(SceneConfig sceneConfig, string storedPath)
        {
            sceneConfig.bgmAssetPath = storedPath ?? string.Empty;
        }
    }

    internal sealed class BranchChoiceSceneFeatureDefinition : SceneFeatureDefinition
    {
        public override string FeatureId => "BranchChoice";
        public override string DisplayName => "分支选择";
        public override string Description => "显示分支选项并跳转到目标场景。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Interaction;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/BranchChoiceFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BranchChoiceSceneFeatureItem";

        protected override SceneFeatureParametersBase CreateDefaultParameters()
        {
            return new BranchChoiceParameters
            {
                options = new[]
                {
                    new BranchOption
                    {
                        optionText = "选项1",
                        targetSceneId = string.Empty,
                        conditionExpression = string.Empty
                    }
                },
                displayAnchor = CornerAnchor.Center,
                showBeforeDialogue = false
            };
        }

        public override void Build(SceneFeatureInlineEditorContext context)
        {
            BranchChoiceParameters parameters = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
            EnsureBranchOptions(parameters, 1);

            context.CreateText(
                $"显示位置：{SceneFeatureDefinitionUtility.GetAnchorLabel(parameters.displayAnchor)}",
                13,
                new Color(0.82f, 0.88f, 0.98f, 1f));

            RectTransform headerRow = context.CreateButtonRow();
            context.CreateButton(headerRow, parameters.showBeforeDialogue ? "对白前显示" : "对白后显示",
                new Color(0.23f, 0.47f, 0.68f, 1f), () =>
                {
                    BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                    EnsureBranchOptions(changed, 1);
                    changed.showBeforeDialogue = !changed.showBeforeDialogue;
                    SaveParameters(context, changed, "分支显示时机已更新。");
                });

            context.CreateButton(headerRow, "切换位置", new Color(0.18f, 0.57f, 0.47f, 1f), () =>
            {
                BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                EnsureBranchOptions(changed, 1);
                changed.displayAnchor = SceneFeatureDefinitionUtility.GetNextAnchor(changed.displayAnchor);
                SaveParameters(context, changed, "分支显示位置已更新。");
            });

            context.CreateButton(headerRow, "添加选项", new Color(0.43f, 0.45f, 0.78f, 1f), () =>
            {
                BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                EnsureBranchOptions(changed, 1);
                List<BranchOption> options = new List<BranchOption>(changed.options ?? Array.Empty<BranchOption>())
                {
                    new BranchOption
                    {
                        optionText = $"选项{(changed.options?.Length ?? 0) + 1}",
                        targetSceneId = string.Empty,
                        conditionExpression = string.Empty
                    }
                };
                changed.options = options.ToArray();
                SaveParameters(context, changed, "分支选项已添加。");
            });

            for (int i = 0; i < parameters.options.Length; i++)
            {
                int optionIndex = i;
                BranchOption option = parameters.options[i] ?? new BranchOption();

                context.CreateText($"选项 {optionIndex + 1}", 13, new Color(0.95f, 0.86f, 0.63f, 1f));
                context.CreateInputField("选项文本", option.optionText, false, value =>
                {
                    UpdateOption(context, optionIndex, branchOption => branchOption.optionText = value ?? string.Empty,
                        "分支选项文本已更新。");
                });

                context.CreateInputField("目标场景ID", option.targetSceneId, false, value =>
                {
                    UpdateOption(context, optionIndex, branchOption => branchOption.targetSceneId = value?.Trim() ?? string.Empty,
                        "分支目标场景已更新。");
                });

                context.CreateInputField("条件表达式（可选）", option.conditionExpression, false, value =>
                {
                    UpdateOption(context, optionIndex, branchOption => branchOption.conditionExpression = value?.Trim() ?? string.Empty,
                        "分支条件已更新。");
                });

                RectTransform optionRow = context.CreateButtonRow();
                context.CreateButton(optionRow, "删除", new Color(0.63f, 0.27f, 0.27f, 1f), () =>
                {
                    BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                    EnsureBranchOptions(changed, 1);
                    if (changed.options.Length <= 1 || optionIndex >= changed.options.Length)
                    {
                        context.ReportStatus("至少保留一个分支选项。", true);
                        return;
                    }

                    List<BranchOption> options = new List<BranchOption>(changed.options);
                    options.RemoveAt(optionIndex);
                    changed.options = options.ToArray();
                    SaveParameters(context, changed, "分支选项已删除。");
                });
            }
        }

        private static void UpdateOption(
            SceneFeatureInlineEditorContext context,
            int optionIndex,
            Action<BranchOption> applyChange,
            string successMessage)
        {
            BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
            EnsureBranchOptions(changed, optionIndex + 1);
            applyChange(changed.options[optionIndex]);
            SaveParameters(context, changed, successMessage);
        }

        private static void SaveParameters(
            SceneFeatureInlineEditorContext context,
            BranchChoiceParameters parameters,
            string successMessage)
        {
            context.FeatureConfig.SetParameters(parameters);
            context.Persist(successMessage, refreshFeatureList: true);
        }

        private static void EnsureBranchOptions(BranchChoiceParameters parameters, int minCount)
        {
            if (parameters.options == null || parameters.options.Length < minCount)
            {
                BranchOption[] options = new BranchOption[minCount];
                if (parameters.options != null)
                {
                    Array.Copy(parameters.options, options, parameters.options.Length);
                }

                parameters.options = options;
            }

            for (int i = 0; i < parameters.options.Length; i++)
            {
                parameters.options[i] ??= new BranchOption();
            }
        }
    }

    internal sealed class CornerPortraitSceneFeatureDefinition : SceneFeatureDefinition
    {
        private static readonly ExtensionFilter[] PortraitFilters =
        {
            new ExtensionFilter("图片文件", "png", "jpg", "jpeg", "bmp"),
            new ExtensionFilter("全部文件", "*")
        };

        public override string FeatureId => "CornerPortrait";
        public override string DisplayName => "角落头像";
        public override string Description => "在屏幕角落显示头像。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Display;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/CornerPortraitFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/CornerPortraitSceneFeatureItem";

        protected override SceneFeatureParametersBase CreateDefaultParameters()
        {
            return new CornerPortraitParameters();
        }

        public override void Build(SceneFeatureInlineEditorContext context)
        {
            CornerPortraitParameters parameters = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
            context.CreateText($"头像：{context.GetDisplayValue(parameters.portraitAssetPath)}", 13, new Color(0.86f, 0.9f, 0.98f, 1f));

            RectTransform assetRow = context.CreateButtonRow();
            context.CreateButton(assetRow, "选择文件", new Color(0.22f, 0.43f, 0.61f, 1f), () =>
            {
                context.SelectAssetFile(PortraitFilters, parameters.portraitAssetPath, storedPath =>
                {
                    CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                    changed.portraitAssetPath = storedPath ?? string.Empty;
                    SaveParameters(context, changed, "角落头像已更新。");
                }, "选择角落头像文件");
            });

            context.CreateButton(assetRow, "资源库选择", new Color(0.18f, 0.56f, 0.48f, 1f), () =>
            {
                context.SelectResourceFromLibrary(ResourceType.Image, parameters.portraitAssetPath, storedPath =>
                {
                    CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                    changed.portraitAssetPath = storedPath ?? string.Empty;
                    SaveParameters(context, changed, "角落头像已从资源库更新。");
                }, "从资源库选择角落头像");
            });

            context.CreateButton(assetRow, "清空", new Color(0.63f, 0.27f, 0.27f, 1f), () =>
            {
                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                changed.portraitAssetPath = string.Empty;
                SaveParameters(context, changed, "角落头像已清空。");
            });

            context.CreateText($"显示位置：{SceneFeatureDefinitionUtility.GetAnchorLabel(parameters.anchor)}", 13,
                new Color(0.95f, 0.86f, 0.63f, 1f));

            RectTransform settingRow = context.CreateButtonRow();
            context.CreateButton(settingRow, "切换位置", new Color(0.23f, 0.47f, 0.68f, 1f), () =>
            {
                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                changed.anchor = SceneFeatureDefinitionUtility.GetNextAnchor(changed.anchor);
                SaveParameters(context, changed, "角落头像位置已更新。");
            });

            CreateFloatInput(context, "X偏移", parameters.offsetX, value =>
            {
                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                changed.offsetX = value;
                SaveParameters(context, changed, "角落头像X偏移已更新。");
            });

            CreateFloatInput(context, "Y偏移", parameters.offsetY, value =>
            {
                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                changed.offsetY = value;
                SaveParameters(context, changed, "角落头像Y偏移已更新。");
            });

            CreateFloatInput(context, "缩放", parameters.scale, value =>
            {
                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                changed.scale = Mathf.Max(0.01f, value);
                SaveParameters(context, changed, "角落头像缩放已更新。");
            });

            CreateFloatInput(context, "持续时间（秒）", parameters.durationSeconds, value =>
            {
                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();
                changed.durationSeconds = Mathf.Max(0f, value);
                SaveParameters(context, changed, "角落头像持续时间已更新。");
            });
        }

        private static void CreateFloatInput(
            SceneFeatureInlineEditorContext context,
            string label,
            float currentValue,
            Action<float> onParsed)
        {
            context.CreateText(label, 13, new Color(0.8f, 0.88f, 0.98f, 1f));
            context.CreateInputField(label, currentValue.ToString("0.###"), false, value =>
            {
                if (!SceneFeatureDefinitionUtility.TryParseFloat(value, currentValue, out float parsedValue))
                {
                    context.ReportStatus($"{label}必须是数字。", true);
                    return;
                }

                onParsed(parsedValue);
            });
        }

        private static void SaveParameters(
            SceneFeatureInlineEditorContext context,
            CornerPortraitParameters parameters,
            string successMessage)
        {
            context.FeatureConfig.SetParameters(parameters);
            context.Persist(successMessage, refreshFeatureList: true);
        }
    }

    internal sealed class SceneJumpSceneFeatureDefinition : SceneFeatureDefinition
    {
        public override string FeatureId => "SceneJump";
        public override string DisplayName => "切换场景";
        public override string Description => "切换到另一个场景。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Transition;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/BranchChoiceFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BranchChoiceSceneFeatureItem";

        protected override SceneFeatureParametersBase CreateDefaultParameters()
        {
            return new SceneJumpParameters();
        }

        public override void Build(SceneFeatureInlineEditorContext context)
        {
            SceneJumpParameters parameters = context.FeatureConfig.GetParameters<SceneJumpParameters>();
            context.CreateText("目标场景ID", 13, new Color(0.8f, 0.88f, 0.98f, 1f));
            context.CreateInputField("输入目标场景ID", parameters.targetSceneId, false, value =>
            {
                SceneJumpParameters changed = context.FeatureConfig.GetParameters<SceneJumpParameters>();
                changed.targetSceneId = value?.Trim() ?? string.Empty;
                context.FeatureConfig.SetParameters(changed);
                context.Persist("切换场景目标已更新。", refreshFeatureList: true);
            });
        }
    }

    internal sealed class EndGameSceneFeatureDefinition : SceneFeatureDefinition
    {
        public override string FeatureId => "EndGame";
        public override string DisplayName => "结束游戏";
        public override string Description => "结束当前预览。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Transition;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/DialogueFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/DialogueSceneFeatureItem";

        public override void Build(SceneFeatureInlineEditorContext context)
        {
            context.CreateText("玩家推进后将结束当前预览。", 13, new Color(0.95f, 0.86f, 0.63f, 1f));
        }
    }

    internal sealed class CallSceneSceneFeatureDefinition : SceneFeatureDefinition
    {
        public override string FeatureId => "CallScene";
        public override string DisplayName => "调用场景";
        public override string Description => "调用子场景并在完成后返回。";
        public override FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Interaction;
        protected override string FeatureOptionPrefabPath => "SceneSystem/FeaturePrefabs/Options/BranchChoiceFeatureOptionButton";
        protected override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BranchChoiceSceneFeatureItem";

        protected override SceneFeatureParametersBase CreateDefaultParameters()
        {
            return new CallSceneParameters();
        }

        public override void Build(SceneFeatureInlineEditorContext context)
        {
            CallSceneParameters parameters = context.FeatureConfig.GetParameters<CallSceneParameters>();
            context.CreateText("目标场景ID", 13, new Color(0.8f, 0.88f, 0.98f, 1f));
            context.CreateInputField("输入目标场景ID", parameters.targetSceneId, false, value =>
            {
                CallSceneParameters changed = context.FeatureConfig.GetParameters<CallSceneParameters>();
                changed.targetSceneId = value?.Trim() ?? string.Empty;
                context.FeatureConfig.SetParameters(changed);
                context.Persist("调用场景目标已更新。", refreshFeatureList: true);
            });
        }
    }

    internal static class SceneFeatureDefinitionRegistry
    {
        private static readonly ExtensionFilter[] ImageFilters =
        {
            new ExtensionFilter("图片文件", "png", "jpg", "jpeg", "bmp"),
            new ExtensionFilter("全部文件", "*")
        };

        private static readonly ExtensionFilter[] AudioFilters =
        {
            new ExtensionFilter("音频文件", "ogg", "wav", "mp3", "flac", "aac", "m4a"),
            new ExtensionFilter("全部文件", "*")
        };

        private static readonly SceneFeatureDefinition[] Definitions =
        {
            new DialogueSceneFeatureDefinition(),
            new BackgroundSceneFeatureDefinition(ImageFilters),
            new PortraitSceneFeatureDefinition(ImageFilters),
            new BgmSceneFeatureDefinition(AudioFilters),
            new BranchChoiceSceneFeatureDefinition(),
            new CornerPortraitSceneFeatureDefinition(),
            new SceneJumpSceneFeatureDefinition(),
            new CallSceneSceneFeatureDefinition(),
            new EndGameSceneFeatureDefinition()
        };

        private static readonly Dictionary<string, SceneFeatureDefinition> DefinitionLookup = CreateDefinitionLookup();
        private static readonly SceneFeatureOption[] FeatureOptions = CreateFeatureOptions();

        public static IReadOnlyList<SceneFeatureDefinition> GetDefinitions()
        {
            return Definitions;
        }

        public static IReadOnlyList<SceneFeatureOption> GetFeatureOptions()
        {
            return FeatureOptions;
        }

        public static bool TryGetDefinition(string featureId, out SceneFeatureDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(featureId))
            {
                definition = null;
                return false;
            }

            return DefinitionLookup.TryGetValue(featureId.Trim(), out definition);
        }

        private static Dictionary<string, SceneFeatureDefinition> CreateDefinitionLookup()
        {
            Dictionary<string, SceneFeatureDefinition> lookup =
                new Dictionary<string, SceneFeatureDefinition>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Definitions.Length; i++)
            {
                SceneFeatureDefinition definition = Definitions[i];
                if (definition == null || string.IsNullOrWhiteSpace(definition.FeatureId))
                {
                    continue;
                }

                lookup[definition.FeatureId] = definition;
            }

            return lookup;
        }

        private static SceneFeatureOption[] CreateFeatureOptions()
        {
            SceneFeatureOption[] options = new SceneFeatureOption[Definitions.Length];
            for (int i = 0; i < Definitions.Length; i++)
            {
                SceneFeatureDefinition definition = Definitions[i];
                options[i] = new SceneFeatureOption
                {
                    featureId = definition.FeatureId,
                    displayName = definition.DisplayName,
                    description = definition.Description
                };
            }

            return options;
        }
    }

    internal static class SceneFeatureDefinitionUtility
    {
        public static bool TryParseFloat(string value, float fallbackValue, out float parsedValue)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                parsedValue = fallbackValue;
                return true;
            }

            return float.TryParse(value.Trim(), out parsedValue);
        }

        public static CornerAnchor GetNextAnchor(CornerAnchor currentAnchor)
        {
            int anchorCount = Enum.GetValues(typeof(CornerAnchor)).Length;
            return (CornerAnchor)(((int)currentAnchor + 1) % anchorCount);
        }

        public static string GetAnchorLabel(CornerAnchor anchor)
        {
            switch (anchor)
            {
                case CornerAnchor.TopLeft:
                    return "左上";
                case CornerAnchor.TopCenter:
                    return "上中";
                case CornerAnchor.TopRight:
                    return "右上";
                case CornerAnchor.CenterLeft:
                    return "左中";
                case CornerAnchor.Center:
                    return "居中";
                case CornerAnchor.CenterRight:
                    return "右中";
                case CornerAnchor.BottomLeft:
                    return "左下";
                case CornerAnchor.BottomCenter:
                    return "下中";
                default:
                    return "右下";
            }
        }
    }
}
