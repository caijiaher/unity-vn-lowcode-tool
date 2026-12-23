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



namespace VisualNovelTool.Runtime.Characters.UI

{

    public sealed class CharacterConfigPanel : MonoBehaviour

    {

        // 角色立绘和表情统一使用图片过滤器，避免文件选择器出现过多无关文件。

        private static readonly ExtensionFilter[] ImageFilters =

        {

            new ExtensionFilter("图片文件", "png", "jpg", "jpeg", "bmp"),

            new ExtensionFilter("全部文件", "*")

        };



        // 配置遮罩层来自场景内固定 UGUI 节点，运行时只负责填充数据和显示控制。

        private RectTransform overlayRoot;



        // 对话框根节点用于刷新动态列表后强制重建布局，避免内容高度错位。

        private RectTransform dialogRoot;



        // 标题文本用于提示当前正在编辑哪个角色，避免误改。

        private Text characterTitleText;



        // 立绘路径文本用于回显当前角色主立绘的存储值。

        private Text portraitPathText;



        // 表情列表容器承载模板项克隆结果，保持运行时复用固定场景结构。

        private RectTransform expressionListContent;



        // 表情列表模板按钮固定存在于场景中，运行时只克隆不重新搭基础结构。

        private Button expressionItemTemplate;



        // 表情编辑输入框用于录入表情 ID 和名称，ID 作为稳定键，名称用于显示。

        private InputField expressionIdInputField;

        private InputField expressionNameInputField;

        private Text expressionAssetPathText;



        // 状态文本用于反馈素材选择、表情编辑和保存结果。

        private Text statusText;



        // 预览节点允许为空，用于兼容不同场景模板；存在时自动启用预览显示。

        private RawImage portraitPreviewRawImage;

        private Image portraitPreviewImage;

        private Text portraitPreviewStatusText;

        private RawImage expressionPreviewRawImage;

        private Image expressionPreviewImage;

        private Text expressionPreviewStatusText;



        private readonly List<ExpressionItemView> expressionItemViews = new List<ExpressionItemView>();



        // 表情业务逻辑下沉到独立管理器，面板只负责输入、列表和状态渲染。

        private readonly ExpressionManager expressionManager = new ExpressionManager();



        // 图片缩略图生成与 UI 预览统一交给预览器，避免各面板重复维护加载逻辑。

        private SpritePreviewer portraitPreviewer;

        private SpritePreviewer expressionPreviewer;



        private Action<CharacterConfig> saveSuccessCallback;

        private Action<string> saveFailedCallback;

        private CharacterConfig pendingCharacterConfig;

        private string pendingCharacterFilePath;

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

            PrepareRuntimeUiState();

            Hide();

            initialized = true;

        }



        private void OnDestroy()

        {

            portraitPreviewer?.Release();

            expressionPreviewer?.Release();

        }



        public void Show(

            CharacterConfig characterConfig,

            string characterFilePath,

            Action<CharacterConfig> onSaved,

            Action<string> onSaveFailed)

        {

            Initialize();



            if (characterConfig == null)

            {

                onSaveFailed?.Invoke("角色配置不能为空。");

                return;

            }



            pendingCharacterConfig = characterConfig.Clone();

            pendingCharacterFilePath = PathManager.NormalizePath(characterFilePath);

            pendingProjectRootPath = ResolveProjectRootPath(pendingCharacterFilePath);

            saveSuccessCallback = onSaved;

            saveFailedCallback = onSaveFailed;



            expressionManager.BindCharacter(pendingCharacterConfig);

            overlayRoot.gameObject.SetActive(true);

            RefreshView();

            SetStatus("已加载角色配置，请继续编辑。" );

        }

        /// <summary>
        /// 用途：关闭角色配置弹层并清理当前编辑上下文。
        /// 约束：只重置角色配置面板内部状态，不影响角色列表和项目状态。
        /// 影响：再次打开时会重新从最新角色配置刷新 UI。
        /// </summary>
        private void Hide()

        {

            if (overlayRoot != null)

            {

                overlayRoot.gameObject.SetActive(false);

            }



            expressionManager.UnbindCharacter();

            pendingCharacterConfig = null;

            pendingCharacterFilePath = string.Empty;

            pendingProjectRootPath = string.Empty;

            saveSuccessCallback = null;

            saveFailedCallback = null;

        }
        // 用途：统一校验并保存角色配置，保证表情列表和素材路径落盘前已规范化。
        public bool TrySaveCharacterConfig(

            string characterFilePath,

            CharacterConfig characterConfig,

            out CharacterConfig savedCharacterConfig,

            out string errorMessage)

        {

            savedCharacterConfig = null;

            errorMessage = string.Empty;



            string normalizedCharacterFilePath = PathManager.NormalizePath(characterFilePath);

            if (string.IsNullOrWhiteSpace(normalizedCharacterFilePath))

            {

                errorMessage = "角色配置校验失败。";

                return false;

            }



            if (characterConfig == null)

            {

                errorMessage = "角色配置不能为空。";

                return false;

            }



            CharacterConfig normalizedConfig = characterConfig.Clone();

            normalizedConfig.characterId = normalizedConfig.characterId?.Trim() ?? string.Empty;

            normalizedConfig.characterName = normalizedConfig.characterName?.Trim() ?? string.Empty;



            if (normalizedConfig.expressions == null)

            {

                normalizedConfig.expressions = new List<CharacterExpressionConfig>();

            }



            HashSet<string> expressionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = normalizedConfig.expressions.Count - 1; i >= 0; i--)

            {

                CharacterExpressionConfig expression = normalizedConfig.expressions[i];

                if (expression == null)

                {

                    normalizedConfig.expressions.RemoveAt(i);

                    continue;

                }



                expression.expressionId = expression.expressionId?.Trim() ?? string.Empty;

                expression.expressionName = expression.expressionName?.Trim() ?? string.Empty;

                if (!expression.IsValid())

                {

                    errorMessage = "表情配置无效，请检查表情 ID 和名称。";

                    return false;

                }



                if (!expressionIds.Add(expression.expressionId))

                {

                    errorMessage = $"表情 ID 重复：{expression.expressionId}";

                    return false;

                }

            }



            if (!normalizedConfig.IsValid())

            {

                errorMessage = "角色配置路径不能为空。";

                return false;

            }



            string projectRootPath = ResolveProjectRootPath(normalizedCharacterFilePath);

            normalizedConfig.portraitAssetPath = NormalizeStoredAssetPath(projectRootPath, normalizedConfig.portraitAssetPath);



            for (int i = 0; i < normalizedConfig.expressions.Count; i++)

            {

                normalizedConfig.expressions[i].expressionAssetPath =

                    NormalizeStoredAssetPath(projectRootPath, normalizedConfig.expressions[i].expressionAssetPath);

            }



            normalizedConfig.MarkUpdated();



            try

            {

                FileManager.WriteJson(normalizedCharacterFilePath, normalizedConfig);

                savedCharacterConfig = normalizedConfig;

                return true;

            }

            catch (Exception exception)

            {

                errorMessage = $"保存角色配置失败：{exception.Message}";

                return false;

            }

        }
        private void CacheUiReferences()

        {

            overlayRoot = RequireChild<RectTransform>("ProjectModalLayer/CharacterConfigOverlay");

            dialogRoot = RequireChild<RectTransform>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog");

            characterTitleText = RequireChild<Text>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ConfigCharacterTitleText");

            portraitPathText = RequireChild<Text>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitPathText");

            expressionListContent = RequireChild<RectTransform>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionListScrollView/Viewport/Content");

            expressionItemTemplate = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionListScrollView/Viewport/Content/ExpressionListItemTemplate");

            expressionIdInputField = RequireChild<InputField>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/ExpressionIdInputField");

            expressionNameInputField = RequireChild<InputField>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/ExpressionNameInputField");

            expressionAssetPathText = RequireChild<Text>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/ExpressionAssetPathText");

            statusText = RequireChild<Text>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ConfigStatusText");



            portraitPreviewRawImage = TryRequireChildFromCandidates<RawImage>(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitPreviewRawImage",

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitSection/PortraitPreviewRawImage");

            portraitPreviewImage = TryRequireChildFromCandidates<Image>(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitPreviewImage",

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitSection/PortraitPreviewImage");

            portraitPreviewStatusText = TryRequireChildFromCandidates<Text>(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitPreviewStatusText",

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitSection/PortraitPreviewStatusText");



            expressionPreviewRawImage = TryRequireChildFromCandidates<RawImage>(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionPreviewRawImage",

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/ExpressionPreviewRawImage");

            expressionPreviewImage = TryRequireChildFromCandidates<Image>(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionPreviewImage",

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/ExpressionPreviewImage");

            expressionPreviewStatusText = TryRequireChildFromCandidates<Text>(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionPreviewStatusText",

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/ExpressionPreviewStatusText");

            resourceBrowserOverlayPanel = GetComponent<ResourceBrowserOverlayPanel>();

        }



        private void RegisterButtonEvents()

        {

            Button selectPortraitButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitButtonsRoot/SelectPortraitButton");

            Button clearPortraitButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitButtonsRoot/ClearPortraitButton");

            Button selectExpressionAssetButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/SelectExpressionAssetButton");

            Button clearExpressionAssetButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/ClearExpressionAssetButton");

            Button selectPortraitFromLibraryButton = EnsureResourceLibraryButton(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/PortraitButtonsRoot",

                "SelectPortraitButton",

                "SelectPortraitFromLibraryButton");

            Button selectExpressionFromLibraryButton = EnsureResourceLibraryButton(

                "ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot",

                "SelectExpressionAssetButton",

                "SelectExpressionFromLibraryButton");

            Button addOrUpdateExpressionButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/AddOrUpdateExpressionButton");

            Button removeExpressionButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ExpressionSection/ExpressionEditRoot/RemoveExpressionButton");

            Button cancelButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ConfigFooterButtons/ConfigCancelButton");

            Button saveButton = RequireChild<Button>("ProjectModalLayer/CharacterConfigOverlay/CharacterConfigDialog/ConfigFooterButtons/SaveCharacterConfigButton");



            selectPortraitButton.onClick.RemoveAllListeners();

            selectPortraitButton.onClick.AddListener(HandleSelectPortraitClicked);

            selectPortraitFromLibraryButton.onClick.RemoveAllListeners();

            selectPortraitFromLibraryButton.onClick.AddListener(HandleSelectPortraitFromLibraryClicked);



            clearPortraitButton.onClick.RemoveAllListeners();

            clearPortraitButton.onClick.AddListener(HandleClearPortraitClicked);



            selectExpressionAssetButton.onClick.RemoveAllListeners();

            selectExpressionAssetButton.onClick.AddListener(HandleSelectExpressionAssetClicked);

            selectExpressionFromLibraryButton.onClick.RemoveAllListeners();

            selectExpressionFromLibraryButton.onClick.AddListener(HandleSelectExpressionAssetFromLibraryClicked);



            clearExpressionAssetButton.onClick.RemoveAllListeners();

            clearExpressionAssetButton.onClick.AddListener(HandleClearExpressionAssetClicked);



            addOrUpdateExpressionButton.onClick.RemoveAllListeners();

            addOrUpdateExpressionButton.onClick.AddListener(HandleAddOrUpdateExpressionClicked);



            removeExpressionButton.onClick.RemoveAllListeners();

            removeExpressionButton.onClick.AddListener(HandleRemoveExpressionClicked);



            cancelButton.onClick.RemoveAllListeners();

            cancelButton.onClick.AddListener(Hide);



            saveButton.onClick.RemoveAllListeners();

            saveButton.onClick.AddListener(HandleSaveClicked);

        }



        private void PrepareRuntimeUiState()

        {

            expressionItemTemplate.gameObject.SetActive(false);



            portraitPreviewer = new SpritePreviewer();

            portraitPreviewer.Initialize(portraitPreviewRawImage, portraitPreviewImage, portraitPreviewStatusText, 256);



            expressionPreviewer = new SpritePreviewer();

            expressionPreviewer.Initialize(expressionPreviewRawImage, expressionPreviewImage, expressionPreviewStatusText, 256);

        }



        private void RefreshView()

        {

            if (pendingCharacterConfig == null)

            {

                return;

            }



            characterTitleText.text = $"角色：{pendingCharacterConfig.characterName}\nID: {pendingCharacterConfig.characterId}";

            portraitPathText.text = GetDisplayValue(pendingCharacterConfig.portraitAssetPath);

            RefreshExpressionList();

            RefreshExpressionEditorView();

            RefreshPortraitPreview();

            RefreshExpressionPreview();

            LayoutRebuilder.ForceRebuildLayoutImmediate(dialogRoot);

        }
        private void RefreshExpressionList()

        {

            ClearExpressionListItems();

            expressionItemViews.Clear();



            IReadOnlyList<CharacterExpressionConfig> expressions = expressionManager.GetExpressions();

            for (int i = 0; i < expressions.Count; i++)

            {

                CharacterExpressionConfig expression = expressions[i];

                if (expression == null)

                {

                    continue;

                }



                CreateExpressionListItem(expression);

            }



            UpdateExpressionItemStyles();

        }



        private void CreateExpressionListItem(CharacterExpressionConfig expression)

        {

            Button itemButton = Instantiate(expressionItemTemplate, expressionListContent);

            itemButton.gameObject.name = $"ExpressionItem_{expression.expressionId}";

            itemButton.gameObject.SetActive(true);

            itemButton.onClick.RemoveAllListeners();

            itemButton.onClick.AddListener(() => SelectExpression(expression.expressionId));



            Text label = itemButton.GetComponentInChildren<Text>(true);

            if (label != null)

            {

                label.alignment = TextAnchor.MiddleLeft;

                label.fontSize = 16;

                label.text = BuildExpressionDisplayText(expression);

            }



            expressionItemViews.Add(new ExpressionItemView

            {

                Button = itemButton,

                Expression = expression

            });

        }



        private void SelectExpression(string expressionId)

        {

            if (!expressionManager.TrySelectExpression(expressionId, out CharacterExpressionConfig expression))

            {

                ClearExpressionEditor();

            }

            else

            {

                expressionIdInputField.text = expression.expressionId;

                expressionNameInputField.text = expression.expressionName;

            }



            RefreshExpressionEditorView();

            RefreshExpressionPreview();

            UpdateExpressionItemStyles();

        }



        private void RefreshExpressionEditorView()

        {

            expressionAssetPathText.text = GetDisplayValue(expressionManager.EditingExpressionAssetPath);

        }



        private void RefreshPortraitPreview()

        {

            if (portraitPreviewer == null)

            {

                return;

            }



            if (!portraitPreviewer.TryPreviewStoredPath(

                    pendingCharacterConfig != null ? pendingCharacterConfig.portraitAssetPath : string.Empty,

                    pendingProjectRootPath,

                    out _))

            {

                portraitPreviewer.ClearPreview("未选择立绘");

            }

        }
        private void RefreshExpressionPreview()

        {

            if (expressionPreviewer == null)

            {

                return;

            }



            if (!expressionPreviewer.TryPreviewStoredPath(

                    expressionManager.EditingExpressionAssetPath,

                    pendingProjectRootPath,

                    out _))

            {

                expressionPreviewer.ClearPreview("未选择表情");

            }

        }
        private void HandleSelectPortraitClicked()

        {

            if (pendingCharacterConfig == null)

            {

                return;

            }



            string initialDirectory = GetInitialDirectoryForPicker(pendingCharacterConfig.portraitAssetPath);

            string[] selectedFiles = StandaloneFileBrowser.OpenFilePanel("选择角色立绘", initialDirectory, ImageFilters, false);

            if (selectedFiles == null || selectedFiles.Length == 0 || string.IsNullOrWhiteSpace(selectedFiles[0]))

            {

                return;

            }



            pendingCharacterConfig.portraitAssetPath = NormalizeStoredAssetPath(pendingProjectRootPath, selectedFiles[0]);

            portraitPathText.text = GetDisplayValue(pendingCharacterConfig.portraitAssetPath);

            RefreshPortraitPreview();

            SetStatus("已选择立绘");

        }
        private void HandleClearPortraitClicked()

        {

            if (pendingCharacterConfig == null)

            {

                return;

            }



            pendingCharacterConfig.portraitAssetPath = string.Empty;

            portraitPathText.text = GetDisplayValue(pendingCharacterConfig.portraitAssetPath);

            RefreshPortraitPreview();

            SetStatus("已清空立绘");

        }
        private void HandleSelectExpressionAssetClicked()

        {

            string initialDirectory = GetInitialDirectoryForPicker(expressionManager.EditingExpressionAssetPath);

            string[] selectedFiles = StandaloneFileBrowser.OpenFilePanel("选择表情图片", initialDirectory, ImageFilters, false);

            if (selectedFiles == null || selectedFiles.Length == 0 || string.IsNullOrWhiteSpace(selectedFiles[0]))

            {

                return;

            }



            string storedPath = NormalizeStoredAssetPath(pendingProjectRootPath, selectedFiles[0]);

            expressionManager.SetEditingExpressionAssetPath(storedPath);

            RefreshExpressionEditorView();

            RefreshExpressionPreview();

            SetStatus("已选择表情素材");

        }
        private void HandleClearExpressionAssetClicked()

        {

            expressionManager.SetEditingExpressionAssetPath(string.Empty);

            RefreshExpressionEditorView();

            RefreshExpressionPreview();

            SetStatus("已清空表情素材");

        }
        // 用途：统一处理表情新增和更新，保证同一 ID 只保留一条记录。
        private void HandleAddOrUpdateExpressionClicked()

        {

            if (!expressionManager.TryAddOrUpdateExpression(

                    expressionIdInputField.text,

                    expressionNameInputField.text,

                    out bool isUpdate,

                    out CharacterExpressionConfig savedExpression,

                    out string errorMessage))

            {

                SetStatus(errorMessage, true);

                return;

            }



            RefreshExpressionList();

            SelectExpression(savedExpression.expressionId);

            SetStatus(isUpdate

                ? $"已更新表情：{savedExpression.expressionName}"

                : $"已新增表情：{savedExpression.expressionName}");

        }
        private void HandleRemoveExpressionClicked()

        {

            if (!expressionManager.TryRemoveSelectedExpression(out string removedExpressionId, out string errorMessage))

            {

                SetStatus(errorMessage, true);

                return;

            }



            ClearExpressionEditor();

            RefreshExpressionList();

            RefreshExpressionEditorView();

            RefreshExpressionPreview();

            SetStatus($"已删除表情：{removedExpressionId}");

        }
        private void UpdateExpressionItemStyles()

        {

            for (int i = 0; i < expressionItemViews.Count; i++)

            {

                ExpressionItemView itemView = expressionItemViews[i];

                bool isSelected = itemView.Expression != null

                                  && string.Equals(

                                      itemView.Expression.expressionId,

                                      expressionManager.SelectedExpressionId,

                                      StringComparison.OrdinalIgnoreCase);



                Image background = itemView.Button.GetComponent<Image>();

                if (background != null)

                {

                    background.color = isSelected

                        ? new Color(0.24f, 0.47f, 0.78f, 1f)

                        : new Color(0.16f, 0.2f, 0.28f, 0.96f);

                }

            }

        }



        private string BuildExpressionDisplayText(CharacterExpressionConfig expression)

        {

            return $"{expression.expressionName} ({expression.expressionId})\n{GetDisplayValue(expression.expressionAssetPath)}";

        }



        private void ClearExpressionEditor()

        {

            if (expressionIdInputField != null)

            {

                expressionIdInputField.text = string.Empty;

            }



            if (expressionNameInputField != null)

            {

                expressionNameInputField.text = string.Empty;

            }

        }



        private void ClearExpressionListItems()

        {

            if (expressionListContent == null || expressionItemTemplate == null)

            {

                return;

            }



            for (int i = expressionListContent.childCount - 1; i >= 0; i--)

            {

                Transform child = expressionListContent.GetChild(i);

                if (child == expressionItemTemplate.transform)

                {

                    continue;

                }



                Destroy(child.gameObject);

            }

        }



        private void HandleSelectPortraitFromLibraryClicked()

        {

            SelectResourceFromLibrary(

                "从资源库选择立绘",

                pendingCharacterConfig != null ? pendingCharacterConfig.portraitAssetPath : string.Empty,

                storedPath =>

                {

                    if (pendingCharacterConfig == null)

                    {

                        return;

                    }



                    pendingCharacterConfig.portraitAssetPath = storedPath;

                    portraitPathText.text = GetDisplayValue(pendingCharacterConfig.portraitAssetPath);

                    RefreshPortraitPreview();

                    SetStatus("已从资源库选择立绘");

                });

        }
        private void HandleSelectExpressionAssetFromLibraryClicked()

        {

            SelectResourceFromLibrary(

                "从资源库选择表情",

                expressionManager.EditingExpressionAssetPath,

                storedPath =>

                {

                    expressionManager.SetEditingExpressionAssetPath(storedPath ?? string.Empty);

                    RefreshExpressionEditorView();

                    RefreshExpressionPreview();

                    SetStatus("已从资源库选择表情");

                });

        }
        // 用途：统一把资源库选择结果回填到现有 storedPath 字段，不改动既有配置结构。
        private void SelectResourceFromLibrary(string dialogTitle, string currentStoredPath, Action<string> assignStoredPath)

        {

            if (assignStoredPath == null)

            {

                return;

            }



            if (resourceBrowserOverlayPanel == null)

            {

                SetStatus("资源库选择器未就绪。", true);

                return;

            }



            resourceBrowserOverlayPanel.Show(dialogTitle, ResourceType.Image, currentStoredPath, storedPath =>

            {

                assignStoredPath(storedPath ?? string.Empty);

            });

        }

        /// <summary>
        /// 用途：保存当前角色配置并在成功后关闭弹层。
        /// 约束：保存前必须把当前表情编辑和立绘选择状态同步回配置对象。
        /// 影响：成功后会通过回调刷新外层角色列表。
        /// </summary>
        private void HandleSaveClicked()

        {

            if (!TrySaveCharacterConfig(

                    pendingCharacterFilePath,

                    pendingCharacterConfig,

                    out CharacterConfig savedCharacterConfig,

                    out string errorMessage))

            {

                SetStatus(errorMessage, true);

                saveFailedCallback?.Invoke(errorMessage);

                return;

            }



            saveSuccessCallback?.Invoke(savedCharacterConfig);

            Hide();

        }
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





        private string GetInitialDirectoryForPicker(string storedPath)

        {

            string resolvedPath = SpritePreviewer.ResolveStoredAssetAbsolutePath(storedPath, pendingProjectRootPath);

            if (FileManager.Exists(resolvedPath))

            {

                return PathManager.NormalizePath(Path.GetDirectoryName(resolvedPath));

            }



            string projectAssetsDirectory = PathManager.GetProjectAssetsDirectoryByRoot(pendingProjectRootPath);

            if (DirectoryManager.Exists(projectAssetsDirectory))

            {

                return projectAssetsDirectory;

            }



            if (DirectoryManager.Exists(pendingProjectRootPath))

            {

                return pendingProjectRootPath;

            }



            return PathManager.ApplicationRootPath;

        }



        // 项目内素材统一转为相对路径，项目外素材保留绝对路径，保证项目迁移后仍能恢复引用。

        private string NormalizeStoredAssetPath(string projectRootPath, string path)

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



        private string ResolveProjectRootPath(string characterFilePath)

        {

            if (!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath))

            {

                return ProjectLoader.CurrentProjectRootPath;

            }



            if (string.IsNullOrWhiteSpace(characterFilePath))

            {

                return string.Empty;

            }



            string characterDirectoryPath = Path.GetDirectoryName(PathManager.NormalizePath(characterFilePath));

            return PathManager.Combine(characterDirectoryPath, "..", "..");

        }



        private string GetDisplayValue(string value)

        {

            return string.IsNullOrWhiteSpace(value) ? "未设置" : value;

        }
        private void SetStatus(string message, bool isError = false)

        {

            if (statusText == null)

            {

                return;

            }



            statusText.color = isError

                ? new Color(0.96f, 0.45f, 0.45f, 1f)

                : new Color(0.95f, 0.81f, 0.41f, 1f);

            statusText.text = message;

        }



        private T RequireChild<T>(string path) where T : Component

        {

            Transform target = transform.Find(path);

            if (target == null)

            {

                throw new InvalidOperationException($"未找到角色配置节点：{path}");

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



        private T TryRequireChildFromCandidates<T>(params string[] candidatePaths) where T : Component

        {

            if (candidatePaths == null || candidatePaths.Length == 0)

            {

                return null;

            }



            for (int i = 0; i < candidatePaths.Length; i++)

            {

                T component = TryRequireChild<T>(candidatePaths[i]);

                if (component != null)

                {

                    return component;

                }

            }



            return null;

        }



        private sealed class ExpressionItemView

        {

            public Button Button;

            public CharacterExpressionConfig Expression;

        }

    }

}

