using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SFB;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Characters.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.ResourceManagement.UI;
using VisualNovelTool.Runtime.Scenes.Execution;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    public sealed partial class SceneListPanel : MonoBehaviour
    {
        // 该开关仅用于开发阶段自动验证“新建→配置→删除”场景流程，默认应保持关闭。
        [SerializeField] private bool autoRunSceneIntegrationTestOnStart;

        // 场景管理根面板固定存在于 WorkspaceRoot 下，运行时只负责数据驱动。
        private RectTransform sceneManagementRoot;

        // 场景列表栏根节点：用于固定左栏宽度，避免交互时布局重新分配导致跳宽。
        private RectTransform sceneListSection;

        // 场景详情区基于固定 UGUI 节点，右上角新建按钮需要相对该节点定位。
        private RectTransform sceneDetailSection;

        // 场景操作按钮区在运行时固定到右上角，保持“新建/刷新/名称排序/配置/删除”布局一致。
        private RectTransform sceneActionButtonsRoot;

        // 搜索输入框用于按场景名称或场景 ID 过滤当前项目内的场景列表。
        private InputField sceneSearchInputField;

        // 列表内容容器负责承载场景项模板的克隆结果。
        private RectTransform sceneListContent;

        // 场景列表模板按钮存在于固定场景结构中，运行时通过克隆显示实际数据。
        private Button sceneListItemTemplate;

        // 功能列表容器用于展示当前场景的功能执行顺序，支持模板克隆和拖拽排序。
        private RectTransform sceneFeatureListContent;

        // 功能列表模板按钮固定存在于场景中，运行时按功能配置克隆生成。

        // 详情标题用于高亮当前选中的场景名称。
        private Text selectedSceneTitleText;

        // 详情文本用于展示对白、背景、立绘、转场和文件路径等场景元数据。
        private Text selectedSceneDetailText;

        // 状态文本用于回显刷新、创建、搜索、配置和删除结果。
        private Text sceneStatusText;

        // 配置按钮用于打开场景配置弹层，编辑对白、背景、立绘、BGM 和转场。
        private Button openSceneConfigButton;

        // 删除按钮用于打开删除确认弹层，并在删除前检查剧本引用。
        private Button deleteSceneButton;

        private Button refreshSceneButton;
        private Button sortByNameButton;
        private Button createSceneButton;
        private Button copySceneIdButton;
        private Button previewSceneButton;
        private Button previewProjectButton;

        private readonly List<SceneItemView> sceneItemViews = new List<SceneItemView>();

        private readonly List<SceneFeatureItemView> sceneFeatureItemViews = new List<SceneFeatureItemView>();

        // 功能内联编辑器注册表：按 featureId 分发具体编辑器实现，降低面板内 switch 耦合。
        private readonly Dictionary<string, ISceneFeatureInlineEditor> inlineFeatureEditors =
            new Dictionary<string, ISceneFeatureInlineEditor>(StringComparer.OrdinalIgnoreCase);

        private ProjectLoader projectLoader;
        private SceneCreator sceneCreator;
        private SceneConfigPanel sceneConfigPanel;
        private SceneDeleter sceneDeleter;
        private ResourceLibraryPanel resourceLibraryPanel;
        private SceneEntry selectedSceneEntry;
        private SceneSortMode currentSortMode = SceneSortMode.Manual;
        private bool sortDescending = true;
        private SceneListItemDragHandler activeDragHandler;
        private RectTransform dragPlaceholder;
        private SceneFeatureItemDragHandler activeFeatureDragHandler;
        private RectTransform featureDragPlaceholder;
        private RectTransform canvasRoot;
        private readonly List<float> dragSlotCenterYs = new List<float>();
        private readonly List<float> featureDragSlotCenterYs = new List<float>();
        private int dragContentBaseSiblingIndex;
        private int featureDragContentBaseSiblingIndex;

        // 运行时功能项内联配置统一使用图片过滤器，避免选择无关文件。
        private static readonly ExtensionFilter[] ImageFilters =
        {
            new ExtensionFilter("图片文件", "png", "jpg", "jpeg", "bmp"),
            new ExtensionFilter("全部文件", "*")
        };

        // BGM 功能项内联配置统一使用音频过滤器，减少误选。
        private static readonly ExtensionFilter[] AudioFilters =
        {
            new ExtensionFilter("音频文件", "ogg", "wav", "mp3", "flac", "aac", "m4a"),
            new ExtensionFilter("全部文件", "*")
        };

        private IEnumerator Start()
        {
            InitializeDependencies();
            CacheUiReferences();
            PrepareRuntimeUiState();
            RefreshSceneList();

            yield return null;

            if (autoRunSceneIntegrationTestOnStart)
            {
                Debug.Log("SceneListPanel integration test started.", this);
                RunIntegrationTest();
            }
        }

        private void OnDestroy()
        {
            if (projectLoader != null)
            {
                projectLoader.ProjectLoaded -= HandleProjectLoaded;
                projectLoader.ProjectCleared -= HandleProjectCleared;
            }

            if (sceneCreator != null)
            {
                sceneCreator.SceneCreated -= HandleSceneCreated;
                sceneCreator.SceneCreateFailed -= HandleSceneCreateFailed;
            }
        }

        private void InitializeDependencies()
        {
            projectLoader = GetComponent<ProjectLoader>() ?? gameObject.AddComponent<ProjectLoader>();
            sceneCreator = GetComponent<SceneCreator>() ?? gameObject.AddComponent<SceneCreator>();
            sceneConfigPanel = GetComponent<SceneConfigPanel>() ?? gameObject.AddComponent<SceneConfigPanel>();
            sceneDeleter = GetComponent<SceneDeleter>() ?? gameObject.AddComponent<SceneDeleter>();
            resourceLibraryPanel = GetComponent<ResourceLibraryPanel>() ?? gameObject.AddComponent<ResourceLibraryPanel>();
            ResourceBrowserOverlayPanel resourceBrowserOverlayPanel =
                GetComponent<ResourceBrowserOverlayPanel>() ?? gameObject.AddComponent<ResourceBrowserOverlayPanel>();

            projectLoader.ProjectLoaded -= HandleProjectLoaded;
            projectLoader.ProjectLoaded += HandleProjectLoaded;
            projectLoader.ProjectCleared -= HandleProjectCleared;
            projectLoader.ProjectCleared += HandleProjectCleared;

            sceneCreator.SceneCreated -= HandleSceneCreated;
            sceneCreator.SceneCreated += HandleSceneCreated;
            sceneCreator.SceneCreateFailed -= HandleSceneCreateFailed;
            sceneCreator.SceneCreateFailed += HandleSceneCreateFailed;

            sceneCreator.Initialize();
            sceneConfigPanel.Initialize();
            sceneDeleter.Initialize();
            resourceLibraryPanel.Initialize();
            resourceBrowserOverlayPanel.Initialize();
            InitializeInlineFeatureEditors();
        }

        private void CacheUiReferences()
        {
            canvasRoot = GetComponent<RectTransform>();
            sceneManagementRoot = RequireChild<RectTransform>("WorkspaceRoot/SceneManagementRoot");
            sceneListSection = RequireChild<RectTransform>("WorkspaceRoot/SceneManagementRoot/SceneListSection");
            sceneDetailSection = RequireChild<RectTransform>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection");
            sceneSearchInputField =
                RequireChild<InputField>("WorkspaceRoot/SceneManagementRoot/SceneListSection/SceneSearchInputField");
            sceneListContent =
                RequireChild<RectTransform>(
                    "WorkspaceRoot/SceneManagementRoot/SceneListSection/SceneListScrollView/Viewport/Content");
            sceneListItemTemplate =
                RequireChild<Button>(
                    "WorkspaceRoot/SceneManagementRoot/SceneListSection/SceneListScrollView/Viewport/Content/SceneListItemTemplate");
            sceneFeatureListContent = RequireChild<RectTransform>(
                "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneFeatureListScrollView/Viewport/Content");
            selectedSceneTitleText =
                RequireChild<Text>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SelectedSceneTitleText");
            selectedSceneDetailText =
                RequireChild<Text>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SelectedSceneDetailText");
            sceneStatusText =
                RequireChild<Text>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneStatusText");
            sceneActionButtonsRoot =
                RequireChild<RectTransform>(
                    "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot");

            refreshSceneButton =
                RequireChild<Button>(
                    "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/RefreshSceneButton");
            sortByNameButton =
                RequireChild<Button>(
                    "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/SortByNameButton");
            createSceneButton =
                TryRequireChild<Button>(
                    "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/CreateSceneButton");
            if (createSceneButton == null)
            {
                createSceneButton =
                    RequireChild<Button>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/CreateSceneButton");
            }
            openSceneConfigButton =
                RequireChild<Button>(
                    "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/OpenSceneConfigButton");
            deleteSceneButton =
                RequireChild<Button>(
                    "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/DeleteSceneButton");

            sceneSearchInputField.onValueChanged.RemoveAllListeners();
            sceneSearchInputField.onValueChanged.AddListener(_ => RefreshSceneList(GetSelectedSceneFilePath()));

            refreshSceneButton.onClick.RemoveAllListeners();
            refreshSceneButton.onClick.AddListener(() => RefreshSceneList(GetSelectedSceneFilePath()));

            sortByNameButton.onClick.RemoveAllListeners();
            sortByNameButton.onClick.AddListener(HandleSortByNameClicked);

            openSceneConfigButton.onClick.RemoveAllListeners();
            openSceneConfigButton.onClick.AddListener(OpenSelectedSceneConfig);

            deleteSceneButton.onClick.RemoveAllListeners();
            deleteSceneButton.onClick.AddListener(DeleteSelectedScene);

            // 时间排序入口已经下线；运行时直接隐藏遗留按钮节点，避免界面上继续出现无效功能。
            Button legacySortByCreatedAtButton =
                TryRequireChild<Button>(
                    "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/SortByCreatedAtButton");
            if (legacySortByCreatedAtButton != null)
            {
                legacySortByCreatedAtButton.gameObject.SetActive(false);
            }

            EnsureCopySceneIdButton();
            EnsurePreviewSceneButton();
            EnsurePreviewProjectButton();
        }

        private void PrepareRuntimeUiState()
        {
            sceneManagementRoot.gameObject.SetActive(true);

            // 列表项视觉状态全部由业务脚本控制，禁用默认 Button 高亮避免拖拽时闪烁。
            sceneListItemTemplate.transition = Selectable.Transition.None;
            sceneListItemTemplate.gameObject.SetActive(false);
            HideLegacySceneFeatureItemTemplate();

            UpdateFeatureListLabelAndLegacyCreateInput();
            StabilizeScenePanelWidths();
            MoveCreateButtonToTopRight();
            OptimizeSceneDetailLayout();
            HideCharacterManagementRoot();
            UpdateSortButtonLabels();
            UpdateDetailState();
            UpdateActionButtons();
        }

        private void EnsureCopySceneIdButton()
        {
            if (copySceneIdButton != null || openSceneConfigButton == null || sceneActionButtonsRoot == null)
            {
                return;
            }

            copySceneIdButton = Instantiate(openSceneConfigButton, sceneActionButtonsRoot);
            copySceneIdButton.gameObject.name = "CopySceneIdButton";
            copySceneIdButton.gameObject.SetActive(true);
            copySceneIdButton.onClick.RemoveAllListeners();
            copySceneIdButton.onClick.AddListener(HandleCopySceneIdClicked);

            Text label = copySceneIdButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "复制场景ID";
                label.fontSize = 15;
            }
        }

        private void HandleCopySceneIdClicked()
        {
            if (selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null ||
                string.IsNullOrWhiteSpace(selectedSceneEntry.SceneConfig.sceneId))
            {
                ShowStatus("当前没有可复制的场景ID。", true, logToConsole: false);
                return;
            }

            GUIUtility.systemCopyBuffer = selectedSceneEntry.SceneConfig.sceneId;
            ShowStatus($"已复制场景ID：{selectedSceneEntry.SceneConfig.sceneId}", logToConsole: false);
        }

        /// <summary>
        /// 预览按钮复用现有配置按钮样式。
        /// 用途：让创作者直接从当前选中场景进入运行时预览，缩短“配置后验证”的往返路径。
        /// </summary>
        private void EnsurePreviewSceneButton()
        {
            if (previewSceneButton != null || openSceneConfigButton == null || sceneActionButtonsRoot == null)
            {
                return;
            }

            previewSceneButton = Instantiate(openSceneConfigButton, sceneActionButtonsRoot);
            previewSceneButton.gameObject.name = "PreviewSceneButton";
            previewSceneButton.gameObject.SetActive(true);
            previewSceneButton.onClick.RemoveAllListeners();
            previewSceneButton.onClick.AddListener(HandlePreviewSelectedSceneClicked);

            Text label = previewSceneButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "预览场景";
                label.fontSize = 15;
            }
        }


        private void HandlePreviewSelectedSceneClicked()
        {
            if (selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null)
            {
                ShowStatus("请先选择要预览的场景。", true, logToConsole: false);
                return;
            }

            if (string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath))
            {
                ShowStatus("当前未打开项目，无法进入场景预览。", true, logToConsole: false);
                return;
            }

            SceneRuntimeExecutor runtimeExecutor = GetComponent<SceneRuntimeExecutor>() ?? gameObject.AddComponent<SceneRuntimeExecutor>();
            // 预览时执行当前选中场景的最新配置快照，避免编辑工作区被运行时逻辑直接修改。
            runtimeExecutor.ExecuteScene(selectedSceneEntry.SceneConfig.Clone(), ProjectLoader.CurrentProjectRootPath);
            ShowStatus($"已进入场景预览：{selectedSceneEntry.SceneConfig.sceneName}", logToConsole: false);
        }

        // 创建按钮放到按钮网格右上角，满足“新建场景入口在右上方”的操作习惯。
        private void MoveCreateButtonToTopRight()
        {
            if (sceneActionButtonsRoot == null || sceneManagementRoot == null)
            {
                return;
            }

            // 将场景操作按钮组固定到场景管理区右上角，避免挂在详情区内造成文字遮挡。
            sceneActionButtonsRoot.SetParent(sceneManagementRoot, false);
            sceneActionButtonsRoot.anchorMin = new Vector2(1f, 1f);
            sceneActionButtonsRoot.anchorMax = new Vector2(1f, 1f);
            sceneActionButtonsRoot.pivot = new Vector2(1f, 1f);
            sceneActionButtonsRoot.anchoredPosition = new Vector2(-16f, -6f);
            sceneActionButtonsRoot.sizeDelta = new Vector2(524f, 164f);
            sceneActionButtonsRoot.SetAsLastSibling();

            LayoutElement rootLayoutElement = sceneActionButtonsRoot.GetComponent<LayoutElement>()
                                              ?? sceneActionButtonsRoot.gameObject.AddComponent<LayoutElement>();
            rootLayoutElement.ignoreLayout = true;
            rootLayoutElement.preferredWidth = 524f;
            rootLayoutElement.preferredHeight = 164f;
            rootLayoutElement.flexibleWidth = -1f;
            rootLayoutElement.flexibleHeight = -1f;

            GridLayoutGroup gridLayoutGroup = sceneActionButtonsRoot.GetComponent<GridLayoutGroup>();
            if (gridLayoutGroup != null)
            {
                gridLayoutGroup.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                gridLayoutGroup.constraintCount = 3;
                gridLayoutGroup.cellSize = new Vector2(168f, 46f);
                gridLayoutGroup.spacing = new Vector2(10f, 10f);
                gridLayoutGroup.childAlignment = TextAnchor.UpperLeft;
            }

            // 固定按钮顺序：新建、刷新、名称排序、预览项目、预览场景、资源库、配置场景、删除场景、复制场景 ID。
            if (createSceneButton != null)
            {
                createSceneButton.transform.SetParent(sceneActionButtonsRoot, true);
                createSceneButton.transform.SetSiblingIndex(0);
            }

            if (refreshSceneButton != null)
            {
                refreshSceneButton.transform.SetSiblingIndex(1);
            }

            if (sortByNameButton != null)
            {
                sortByNameButton.transform.SetSiblingIndex(2);
            }

            if (previewProjectButton != null)
            {
                previewProjectButton.transform.SetSiblingIndex(3);
            }

            if (previewSceneButton != null)
            {
                previewSceneButton.transform.SetSiblingIndex(4);
            }

            Button openResourceLibraryButton =
                TryRequireChild<Button>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/OpenResourceLibraryButton");
            if (openResourceLibraryButton != null)
            {
                openResourceLibraryButton.transform.SetSiblingIndex(6);
            }

            if (openSceneConfigButton != null)
            {
                openSceneConfigButton.transform.SetSiblingIndex(7);
            }

            if (deleteSceneButton != null)
            {
                deleteSceneButton.transform.SetSiblingIndex(8);
            }

            if (copySceneIdButton != null)
            {
                copySceneIdButton.transform.SetSiblingIndex(9);
            }
        }

        // 场景管理主区域采用“左栏固定 + 右栏自适应”，确保输入框聚焦或按钮点击后布局不再抖动。
        /// <summary>
        /// 隐藏旧的功能项模板节点。
        /// 用途：功能列表已改为按功能定义强制加载 prefab，这里仅避免场景中遗留模板节点在运行时露出。
        /// </summary>
        private void HideLegacySceneFeatureItemTemplate()
        {
            Button legacyTemplate = TryRequireChild<Button>(
                "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneFeatureListScrollView/Viewport/Content/SceneFeatureItemTemplate");
            if (legacyTemplate == null)
            {
                return;
            }

            legacyTemplate.transition = Selectable.Transition.None;
            legacyTemplate.gameObject.SetActive(false);
        }

        private void StabilizeScenePanelWidths()
        {
            if (sceneManagementRoot == null || sceneListSection == null || sceneDetailSection == null)
            {
                return;
            }

            HorizontalLayoutGroup rootLayoutGroup = sceneManagementRoot.GetComponent<HorizontalLayoutGroup>();
            if (rootLayoutGroup != null)
            {
                rootLayoutGroup.childControlWidth = true;
                // 关闭强制扩展，避免 Unity 在重建布局时把左栏重新拉伸。
                rootLayoutGroup.childForceExpandWidth = false;
            }

            LayoutElement listSectionLayout = sceneListSection.GetComponent<LayoutElement>()
                                              ?? sceneListSection.gameObject.AddComponent<LayoutElement>();
            listSectionLayout.minWidth = 560f;
            listSectionLayout.preferredWidth = 560f;
            listSectionLayout.flexibleWidth = 0f;
            listSectionLayout.flexibleHeight = 1f;

            LayoutElement detailSectionLayout = sceneDetailSection.GetComponent<LayoutElement>()
                                                ?? sceneDetailSection.gameObject.AddComponent<LayoutElement>();
            detailSectionLayout.minWidth = 900f;
            detailSectionLayout.preferredWidth = -1f;
            detailSectionLayout.flexibleWidth = 1f;
            detailSectionLayout.flexibleHeight = 1f;

            LayoutRebuilder.ForceRebuildLayoutImmediate(sceneManagementRoot);
        }

        private void OptimizeSceneDetailLayout()
        {
            // 详情文本区高度收敛，避免文本溢出覆盖下方“功能列表”标题。
            LayoutElement detailLayout = selectedSceneDetailText != null
                ? selectedSceneDetailText.GetComponent<LayoutElement>() ??
                  selectedSceneDetailText.gameObject.AddComponent<LayoutElement>()
                : null;
            if (detailLayout != null)
            {
                detailLayout.preferredHeight = 136f;
                detailLayout.flexibleHeight = 0f;
            }

            if (selectedSceneDetailText != null)
            {
                selectedSceneDetailText.fontSize = 18;
                selectedSceneDetailText.verticalOverflow = VerticalWrapMode.Truncate;
                selectedSceneDetailText.horizontalOverflow = HorizontalWrapMode.Wrap;
                selectedSceneDetailText.lineSpacing = 1.05f;
            }

            // 状态栏只保留一行提示高度，把更多可视空间释放给功能列表区。
            LayoutElement statusLayout = sceneStatusText != null
                ? sceneStatusText.GetComponent<LayoutElement>() ??
                  sceneStatusText.gameObject.AddComponent<LayoutElement>()
                : null;
            if (statusLayout != null)
            {
                statusLayout.preferredHeight = 42f;
                statusLayout.flexibleHeight = 0f;
            }

            if (sceneStatusText != null)
            {
                sceneStatusText.fontSize = 16;
                sceneStatusText.verticalOverflow = VerticalWrapMode.Truncate;
                sceneStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            }

            // 放大功能列表滚动区，保障后续新增功能时仍有足够编辑视野。
            Transform featureListScrollViewTransform =
                transform.Find("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneFeatureListScrollView");
            if (featureListScrollViewTransform != null)
            {
                LayoutElement featureListLayout = featureListScrollViewTransform.GetComponent<LayoutElement>()
                                                  ?? featureListScrollViewTransform.gameObject
                                                      .AddComponent<LayoutElement>();
                featureListLayout.preferredHeight = 360f;
                featureListLayout.flexibleHeight = 1f;
            }
        }


        // 旧输入区改成功能列表区后，运行时统一修正文案并隐藏旧输入框节点。
        private void UpdateFeatureListLabelAndLegacyCreateInput()
        {
            Text featureListLabelText =
                TryRequireChild<Text>("WorkspaceRoot/SceneManagementRoot/SceneDetailSection/CreateSceneLabelText");
            if (featureListLabelText != null)
            {
                featureListLabelText.text = "功能列表（拖拽排序 + 内联配置）";
            }

            // 场景详情区不再承担新建场景命名职责，遗留输入框统一隐藏，
            // 避免它们继续占用详情面板空间或和功能列表产生视觉混淆。
            Transform createSceneInput = transform.Find(
                "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/CreateSceneNameInputField");
            if (createSceneInput != null)
            {
                createSceneInput.gameObject.SetActive(false);
            }

            Transform legacySceneNameInput = transform.Find(
                "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneNameInputField");
            if (legacySceneNameInput != null)
            {
                legacySceneNameInput.gameObject.SetActive(false);
            }
        }

        // 角色管理区在当前版本从主工作区移除，避免和场景配置流程并行造成界面干扰。
        private void HideCharacterManagementRoot()
        {
            CharacterListPanel characterListPanel = GetComponent<CharacterListPanel>();
            if (characterListPanel != null)
            {
                // 禁用角色管理脚本，防止其在 Start 时再次把角色区域设为显示。
                characterListPanel.enabled = false;
            }

            Transform characterRoot = transform.Find("WorkspaceRoot/CharacterManagementRoot");
            if (characterRoot != null)
            {
                characterRoot.gameObject.SetActive(false);
            }
        }

        private void HandleProjectLoaded(ProjectConfig projectConfig, string projectRootPath)
        {
            sceneCreator.SetInteractable(true);
            HideCharacterManagementRoot();
            resourceLibraryPanel?.HandleProjectContextChanged(projectRootPath);
            RefreshSceneList();
            ShowStatus($"已加载项目场景目录: {PathManager.GetProjectSceneConfigsDirectoryByRoot(projectRootPath)}");
        }

        private void HandleProjectCleared()
        {
            sceneCreator.SetInteractable(false);
            sceneCreator.ClearInput();
            selectedSceneEntry = null;
            HideCharacterManagementRoot();
            resourceLibraryPanel?.HandleProjectContextChanged(string.Empty);
            RefreshSceneList();
        }

        private void HandleSceneCreated(SceneCreationResult result)
        {
            RefreshSceneList(result.SceneFilePath);
            ShowStatus($"场景创建成功: {result.SceneConfig.sceneName}");
        }

        private void HandleSceneCreateFailed(string errorMessage)
        {
            ShowStatus(errorMessage, true);
        }

        private void OpenSelectedSceneConfig()
        {
            if (selectedSceneEntry == null)
            {
                ShowStatus("请先选择要配置的场景。", true);
                return;
            }

            SceneEntry configuringEntry = selectedSceneEntry;
            sceneConfigPanel.Show(
                configuringEntry.SceneConfig,
                configuringEntry.SceneFilePath,
                savedSceneConfig =>
                {
                    RefreshSceneList(configuringEntry.SceneFilePath);
                    ShowStatus($"场景配置已保存: {savedSceneConfig.sceneName}");
                },
                errorMessage => ShowStatus(errorMessage, true));
        }

        private void DeleteSelectedScene()
        {
            if (selectedSceneEntry == null)
            {
                ShowStatus("请先选择要删除的场景。", true);
                return;
            }

            SceneEntry deletingEntry = selectedSceneEntry;
            sceneDeleter.Show(
                deletingEntry.SceneConfig,
                deletingEntry.SceneFilePath,
                deletedSceneConfig =>
                {
                    RefreshSceneList();
                    ShowStatus($"场景已删除: {deletedSceneConfig.sceneName}");
                },
                errorMessage => ShowStatus(errorMessage, true));
        }

        private void HandleSortByNameClicked()
        {
            if (currentSortMode == SceneSortMode.Name)
            {
                sortDescending = !sortDescending;
            }
            else
            {
                currentSortMode = SceneSortMode.Name;
                sortDescending = false;
            }

            RefreshSceneList(GetSelectedSceneFilePath());
        }

        private void RefreshSceneList()
        {
            RefreshSceneList(null);
        }

        // 刷新时会重建当前项目的场景列表，并尽量保留用户原先选中的场景，避免配置或排序后焦点丢失。
        private void RefreshSceneList(string preferredSceneFilePath)
        {
            ClearSceneListItems();
            sceneItemViews.Clear();
            ClearSceneFeatureListItems();
            sceneFeatureItemViews.Clear();

            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                SelectScene(null);
                ShowStatus("请先从项目浏览器打开一个项目。", logToConsole: false);
                return;
            }

            string sceneDirectoryPath = PathManager.GetProjectSceneConfigsDirectoryByRoot(projectRootPath);
            DirectoryManager.CreateDirectory(sceneDirectoryPath);

            List<SceneEntry> entries = LoadSceneEntries(projectRootPath);
            if (entries.Count == 0)
            {
                SelectScene(null);
                ShowStatus($"当前项目还没有场景: {sceneDirectoryPath}", logToConsole: false);
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                CreateSceneListItem(entries[i]);
            }

            string selectedSceneFilePath = !string.IsNullOrWhiteSpace(preferredSceneFilePath)
                ? PathManager.NormalizePath(preferredSceneFilePath)
                : GetSelectedSceneFilePath();

            SceneEntry targetEntry = entries.Find(entry => PathsEqual(entry.SceneFilePath, selectedSceneFilePath));
            SelectScene(targetEntry ?? entries[0]);
            ShowStatus($"场景列表已刷新，共 {entries.Count} 项。", logToConsole: false);
        }

        // 只加载当前项目下有效的场景配置，并在这里统一完成搜索过滤与排序，避免 UI 层再做重复判断。
        private List<SceneEntry> LoadSceneEntries(string projectRootPath)
        {
            List<SceneEntry> entries = new List<SceneEntry>();
            string keyword = sceneSearchInputField != null
                ? (sceneSearchInputField.text?.Trim() ?? string.Empty)
                : string.Empty;
            List<SceneConfigFileRecord> sceneRecords = SceneConfigQuery.LoadValidSceneRecords(projectRootPath, false);
            for (int i = 0; i < sceneRecords.Count; i++)
            {
                SceneConfigFileRecord sceneRecord = sceneRecords[i];
                SceneConfig sceneConfig = sceneRecord?.sceneConfig;
                if (sceneConfig == null)
                {
                    continue;
                }

                if (!MatchesSearch(sceneConfig, keyword))
                {
                    continue;
                }

                entries.Add(new SceneEntry
                {
                    SceneFilePath = sceneRecord.sceneFilePath,
                    SceneConfig = sceneConfig
                });
            }

            entries.Sort(CompareSceneEntries);
            return entries;
        }

        private bool MatchesSearch(SceneConfig sceneConfig, string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
            {
                return true;
            }

            return sceneConfig.sceneName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
                   || sceneConfig.sceneId.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void CreateSceneListItem(SceneEntry entry)
        {
            Button itemButton = Instantiate(sceneListItemTemplate, sceneListContent);
            itemButton.gameObject.name = $"SceneItem_{entry.SceneConfig.sceneId}";
            itemButton.gameObject.SetActive(true);
            itemButton.onClick.RemoveAllListeners();
            itemButton.transition = Selectable.Transition.None;

            // 列表项标题必须始终同步场景配置里的场景名称，不能继续沿用模板默认文案，
            // 否则创作者会误以为新建和重命名没有生效。
            Text labelText = itemButton.GetComponentInChildren<Text>(true);
            if (labelText != null)
            {
                string displaySceneName = entry != null && entry.SceneConfig != null
                    ? entry.SceneConfig.sceneName?.Trim() ?? string.Empty
                    : string.Empty;
                labelText.text = string.IsNullOrWhiteSpace(displaySceneName)
                    ? "未命名场景"
                    : displaySceneName;
            }

            Image background = itemButton.GetComponent<Image>();
            if (background != null)
            {
                background.color = new Color(0.16f, 0.2f, 0.28f, 0.96f);
            }

            SceneItemView itemView = new SceneItemView
            {
                Button = itemButton,
                Entry = entry
            };

            SceneListItemDragHandler dragHandler = itemButton.GetComponent<SceneListItemDragHandler>() ??
                                                   itemButton.gameObject.AddComponent<SceneListItemDragHandler>();
            dragHandler.Initialize(this, entry.SceneFilePath);
            itemView.DragHandler = dragHandler;

            itemButton.onClick.AddListener(() => SelectScene(itemView.Entry));
            sceneItemViews.Add(itemView);
        }

        // 功能列表只渲染当前选中场景，排序结果会直接回写该场景配置文件中的功能顺序。
        private void RefreshSceneFeatureList()
        {
            ClearSceneFeatureListItems();
            sceneFeatureItemViews.Clear();

            if (selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null)
            {
                return;
            }

            selectedSceneEntry.SceneConfig.sceneFeatures ??= new List<SceneFeatureConfig>();
            //if (TryNormalizeSelectedSceneFeatures())
            // 兼容清理：移除已下线功能和重复功能，避免旧配置残留导致界面与执行顺序不一致。
            if (TryNormalizeSelectedSceneFeatures())
            {
                TryPersistSelectedSceneConfig("已移除不再支持的功能配置。", refreshFeatureList: false);
            }

            int createdFeatureItemCount = 0;
            for (int i = 0; i < selectedSceneEntry.SceneConfig.sceneFeatures.Count; i++)
            {
                SceneFeatureConfig featureConfig = selectedSceneEntry.SceneConfig.sceneFeatures[i];
                if (featureConfig == null)
                {
                    continue;
                }

                string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
                if (string.IsNullOrWhiteSpace(normalizedFeatureId))
                {
                    continue;
                }

                CreateSceneFeatureListItem(featureConfig, i);
                createdFeatureItemCount++;
            }

            if (createdFeatureItemCount == 0)
            {
                CreateEmptySceneFeatureListItem();
            }
        }

        /*

        // 对场景功能列表做规范化：仅保留当前支持的功能且去重，保证保存数据与当前产品能力一致。
        */
        private bool TryNormalizeSelectedSceneFeatures()
        {
            if (selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null)
            {
                return false;
            }

            selectedSceneEntry.SceneConfig.sceneFeatures ??= new List<SceneFeatureConfig>();
            List<SceneFeatureConfig> sourceFeatures = selectedSceneEntry.SceneConfig.sceneFeatures;
            List<SceneFeatureConfig> normalizedFeatures = new List<SceneFeatureConfig>(sourceFeatures.Count);
            HashSet<string> featureIdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < sourceFeatures.Count; i++)
            {
                SceneFeatureConfig featureConfig = sourceFeatures[i];
                if (featureConfig == null)
                {
                    continue;
                }

                string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
                if (string.IsNullOrWhiteSpace(normalizedFeatureId) || !featureIdSet.Add(normalizedFeatureId))
                {
                    continue;
                }

                // 规范化时保留功能完整配置，避免拖拽排序和刷新后丢失参数。
                SceneFeatureConfig normalizedFeatureConfig = featureConfig.Clone();
                normalizedFeatureConfig.featureId = normalizedFeatureId;
                normalizedFeatures.Add(normalizedFeatureConfig);
            }

            if (normalizedFeatures.Count == sourceFeatures.Count)
            {
                bool allSame = true;
                for (int i = 0; i < sourceFeatures.Count; i++)
                {
                    if (sourceFeatures[i] == null ||
                        !string.Equals(
                            SceneFeatureManager.NormalizeFeatureId(sourceFeatures[i].featureId),
                            normalizedFeatures[i].featureId,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        allSame = false;
                        break;
                    }
                }

                if (allSame)
                {
                    return false;
                }
            }

            selectedSceneEntry.SceneConfig.sceneFeatures = normalizedFeatures;
            selectedSceneEntry.SceneConfig.MarkUpdated();
            return true;
        }

        private void CreateSceneFeatureListItem(SceneFeatureConfig featureConfig, int index)
        {
            if (featureConfig == null)
            {
                return;
            }

            string featureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
            if (!SceneFeatureManager.TryGetFeatureDefinition(featureId, out SceneFeatureDefinition definition))
            {
                return;
            }

            // 功能项按钮的实例化和基础样式交给功能定义类处理，便于后续切换到专属预制。
            Button itemButton = definition.CreateFeatureItemButton(sceneFeatureListContent, index);
            if (itemButton == null)
            {
                return;
            }

            Text labelText = itemButton.GetComponentInChildren<Text>(true);
            Font editorFont = labelText != null
                ? labelText.font
                : Resources.GetBuiltinResource<Font>("Arial.ttf");

            BuildInlineFeatureEditor(itemButton, featureConfig, editorFont);
            CreateSceneFeatureRemoveButton(itemButton, featureId, editorFont);

            SceneFeatureItemView itemView = new SceneFeatureItemView
            {
                Button = itemButton,
                FeatureId = featureId
            };

            SceneFeatureItemDragHandler dragHandler = itemButton.GetComponent<SceneFeatureItemDragHandler>() ??
                                                      itemButton.gameObject.AddComponent<SceneFeatureItemDragHandler>();
            dragHandler.Initialize(this, featureId);
            itemView.DragHandler = dragHandler;
            sceneFeatureItemViews.Add(itemView);
        }

        /*

        // 功能列表为空时显示占位提示，明确“点击配置场景添加功能”的下一步操作。
        // 每个功能项右下角提供独立删除按钮，减少“先打开配置再删功能”的操作层级。
        */
        private void CreateSceneFeatureRemoveButton(Button itemButton, string featureId, Font editorFont)
        {
            if (itemButton == null)
            {
                return;
            }

            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureId);
            if (string.IsNullOrWhiteSpace(normalizedFeatureId))
            {
                return;
            }

            GameObject removeButtonObject = new GameObject(
                "RemoveFeatureButton",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            RectTransform removeButtonRectTransform = removeButtonObject.GetComponent<RectTransform>();
            removeButtonRectTransform.SetParent(itemButton.transform, false);
            removeButtonRectTransform.anchorMin = new Vector2(1f, 0f);
            removeButtonRectTransform.anchorMax = new Vector2(1f, 0f);
            removeButtonRectTransform.pivot = new Vector2(1f, 0f);
            removeButtonRectTransform.anchoredPosition = new Vector2(-10f, 8f);
            removeButtonRectTransform.sizeDelta = new Vector2(74f, 28f);

            LayoutElement buttonLayoutElement = removeButtonObject.GetComponent<LayoutElement>();
            buttonLayoutElement.ignoreLayout = true;

            Image removeButtonImage = removeButtonObject.GetComponent<Image>();
            removeButtonImage.color = new Color(0.62f, 0.24f, 0.24f, 0.96f);

            Button removeButton = removeButtonObject.GetComponent<Button>();
            removeButton.transition = Selectable.Transition.ColorTint;
            removeButton.onClick.RemoveAllListeners();
            removeButton.onClick.AddListener(() => TryRemoveSceneFeature(normalizedFeatureId));

            GameObject labelObject =
                new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform labelRectTransform = labelObject.GetComponent<RectTransform>();
            labelRectTransform.SetParent(removeButtonRectTransform, false);
            labelRectTransform.anchorMin = Vector2.zero;
            labelRectTransform.anchorMax = Vector2.one;
            labelRectTransform.offsetMin = Vector2.zero;
            labelRectTransform.offsetMax = Vector2.zero;

            Text labelText = labelObject.GetComponent<Text>();
            labelText.font = editorFont != null ? editorFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelText.fontSize = 13;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.color = Color.white;
            labelText.text = "删除";
            labelText.supportRichText = false;
        }

        // 功能删除后立即落盘并刷新功能列表，保证“所见即执行顺序”与场景配置文件保持一致。
        private void TryRemoveSceneFeature(string featureId)
        {
            if (selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null)
            {
                return;
            }

            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureId);
            if (string.IsNullOrWhiteSpace(normalizedFeatureId))
            {
                ShowStatus("目标功能无效，无法删除。", true);
                return;
            }

            List<SceneFeatureConfig> sceneFeatures = selectedSceneEntry.SceneConfig.sceneFeatures;
            if (sceneFeatures == null || sceneFeatures.Count == 0)
            {
                ShowStatus("当前场景没有可删除的功能。", false);
                return;
            }

            int removedFeatureCount = sceneFeatures.RemoveAll(featureConfig =>
                featureConfig != null
                && string.Equals(
                    SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId),
                    normalizedFeatureId,
                    StringComparison.OrdinalIgnoreCase));
            if (removedFeatureCount <= 0)
            {
                ShowStatus($"未找到功能：{SceneFeatureManager.GetDisplayName(normalizedFeatureId)}", false);
                return;
            }

            TryPersistSelectedSceneConfig(
                $"已删除功能：{SceneFeatureManager.GetDisplayName(normalizedFeatureId)}",
                refreshFeatureList: true);
        }

        private void CreateEmptySceneFeatureListItem()
        {
            GameObject itemObject = new GameObject(
                "SceneFeatureEmptyHintItem",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            RectTransform itemRectTransform = itemObject.GetComponent<RectTransform>();
            itemRectTransform.SetParent(sceneFeatureListContent, false);

            Button itemButton = itemObject.GetComponent<Button>();
            itemButton.gameObject.SetActive(true);
            itemButton.interactable = false;
            itemButton.transition = Selectable.Transition.None;
            itemButton.onClick.RemoveAllListeners();

            Image itemBackground = itemObject.GetComponent<Image>();
            itemBackground.color = new Color(0.13f, 0.17f, 0.24f, 0.72f);

            GameObject labelObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform labelRectTransform = labelObject.GetComponent<RectTransform>();
            labelRectTransform.SetParent(itemRectTransform, false);
            labelRectTransform.anchorMin = Vector2.zero;
            labelRectTransform.anchorMax = Vector2.one;
            labelRectTransform.offsetMin = new Vector2(14f, 8f);
            labelRectTransform.offsetMax = new Vector2(-14f, -8f);

            Text labelText = labelObject.GetComponent<Text>();
            labelText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelText.alignment = TextAnchor.MiddleLeft;
            labelText.fontSize = 15;
            labelText.color = new Color(0.88f, 0.92f, 0.98f, 1f);
            labelText.supportRichText = false;
            labelText.text = "暂无功能，点击“配置场景”添加。";

            LayoutElement layoutElement = itemButton.GetComponent<LayoutElement>() ??
                                          itemButton.gameObject.AddComponent<LayoutElement>();
            layoutElement.preferredHeight = 62f;

            SceneFeatureItemDragHandler dragHandler = itemButton.GetComponent<SceneFeatureItemDragHandler>();
            if (dragHandler != null)
            {
                Destroy(dragHandler);
            }
        }

        public void HandleFeatureItemBeginDrag(SceneFeatureItemDragHandler dragHandler, PointerEventData eventData)
        {
            if (!CanStartFeatureDrag(dragHandler))
            {
                return;
            }

            dragHandler.EnsureRuntimeComponents();

            activeFeatureDragHandler = dragHandler;
            CacheFeatureDragSlotCenters(dragHandler);
            featureDragPlaceholder = CreateFeatureDragPlaceholder(dragHandler);
            featureDragPlaceholder.SetSiblingIndex(dragHandler.transform.GetSiblingIndex());

            dragHandler.ItemCanvasGroup.alpha = 0.82f;
            dragHandler.ItemCanvasGroup.blocksRaycasts = false;
            dragHandler.ItemLayoutElement.ignoreLayout = true;
            dragHandler.ItemRectTransform.SetParent(canvasRoot, true);
            dragHandler.ItemRectTransform.SetAsLastSibling();

            UpdateDraggedFeatureItemPosition(dragHandler, eventData);
            UpdateFeatureDragPlaceholderPosition(eventData);
        }

        public void HandleFeatureItemDrag(SceneFeatureItemDragHandler dragHandler, PointerEventData eventData)
        {
            if (activeFeatureDragHandler != dragHandler)
            {
                return;
            }

            dragHandler.EnsureRuntimeComponents();
            UpdateDraggedFeatureItemPosition(dragHandler, eventData);
            UpdateFeatureDragPlaceholderPosition(eventData);
        }

        public void HandleFeatureItemEndDrag(SceneFeatureItemDragHandler dragHandler, PointerEventData eventData)
        {
            if (activeFeatureDragHandler != dragHandler)
            {
                return;
            }

            dragHandler.EnsureRuntimeComponents();

            int targetSiblingIndex = featureDragPlaceholder != null
                ? featureDragPlaceholder.GetSiblingIndex()
                : sceneFeatureListContent.childCount - 1;

            dragHandler.ItemRectTransform.SetParent(sceneFeatureListContent, false);
            dragHandler.ItemRectTransform.SetSiblingIndex(targetSiblingIndex);
            dragHandler.ItemRectTransform.localScale = Vector3.one;
            dragHandler.ItemCanvasGroup.alpha = 1f;
            dragHandler.ItemCanvasGroup.blocksRaycasts = true;
            dragHandler.ItemLayoutElement.ignoreLayout = false;

            if (featureDragPlaceholder != null)
            {
                Destroy(featureDragPlaceholder.gameObject);
                featureDragPlaceholder = null;
            }

            activeFeatureDragHandler = null;
            featureDragSlotCenterYs.Clear();
            CommitSceneFeatureOrder();
        }

        public void HandleItemBeginDrag(SceneListItemDragHandler dragHandler, PointerEventData eventData)
        {
            if (!CanStartManualDrag(dragHandler))
            {
                return;
            }

            dragHandler.EnsureRuntimeComponents();

            activeDragHandler = dragHandler;
            CacheDragSlotCenters(dragHandler);
            dragPlaceholder = CreateDragPlaceholder(dragHandler);
            dragPlaceholder.SetSiblingIndex(dragHandler.transform.GetSiblingIndex());

            dragHandler.ItemCanvasGroup.alpha = 0.82f;
            dragHandler.ItemCanvasGroup.blocksRaycasts = false;
            dragHandler.ItemLayoutElement.ignoreLayout = true;
            dragHandler.ItemRectTransform.SetParent(canvasRoot, true);
            dragHandler.ItemRectTransform.SetAsLastSibling();

            UpdateDraggedItemPosition(dragHandler, eventData);
            UpdateDragPlaceholderPosition(eventData);
        }

        public void HandleItemDrag(SceneListItemDragHandler dragHandler, PointerEventData eventData)
        {
            if (activeDragHandler != dragHandler)
            {
                return;
            }

            dragHandler.EnsureRuntimeComponents();

            UpdateDraggedItemPosition(dragHandler, eventData);
            UpdateDragPlaceholderPosition(eventData);
        }

        public void HandleItemEndDrag(SceneListItemDragHandler dragHandler, PointerEventData eventData)
        {
            if (activeDragHandler != dragHandler)
            {
                return;
            }

            dragHandler.EnsureRuntimeComponents();

            int targetSiblingIndex = dragPlaceholder != null
                ? dragPlaceholder.GetSiblingIndex()
                : sceneListContent.childCount - 1;
            dragHandler.ItemRectTransform.SetParent(sceneListContent, false);
            dragHandler.ItemRectTransform.SetSiblingIndex(targetSiblingIndex);
            dragHandler.ItemRectTransform.localScale = Vector3.one;
            dragHandler.ItemCanvasGroup.alpha = 1f;
            dragHandler.ItemCanvasGroup.blocksRaycasts = true;
            dragHandler.ItemLayoutElement.ignoreLayout = false;

            if (dragPlaceholder != null)
            {
                Destroy(dragPlaceholder.gameObject);
                dragPlaceholder = null;
            }

            activeDragHandler = null;
            dragSlotCenterYs.Clear();
            CommitManualSortOrder(dragHandler.SceneFilePath);
        }

        private void SelectScene(SceneEntry entry)
        {
            TryPersistCurrentSceneBeforeSelectionChange(entry);
            selectedSceneEntry = entry;
            RefreshSceneFeatureList();
            UpdateDetailState();
            UpdateSceneItemStyles();
        }

        /// <summary>
        /// 用途：在切换当前选中场景前，尽量先把内联编辑区已经写回 `SceneConfig` 的内容同步落盘，避免多行输入尚未触发 `onEndEdit` 时切场景导致内容回退。
        /// 约束：这里只做轻量兜底保存；若保存失败，只保留内存中的当前值并提示错误，不阻断场景切换流程。
        /// 影响：对白等功能在第一次编辑后立即切换到其他场景时，返回原场景后更不容易看到输入框被旧数据覆盖。
        /// </summary>
        private void TryPersistCurrentSceneBeforeSelectionChange(SceneEntry nextEntry)
        {
            if (sceneConfigPanel == null || selectedSceneEntry == null || ReferenceEquals(selectedSceneEntry, nextEntry))
            {
                return;
            }

            if (selectedSceneEntry.SceneConfig == null || string.IsNullOrWhiteSpace(selectedSceneEntry.SceneFilePath))
            {
                return;
            }

            if (!sceneConfigPanel.TrySaveSceneConfig(
                    selectedSceneEntry.SceneFilePath,
                    selectedSceneEntry.SceneConfig,
                    out SceneConfig savedSceneConfig,
                    out string errorMessage))
            {
                if (!string.IsNullOrWhiteSpace(errorMessage))
                {
                    ShowStatus(errorMessage, true);
                }

                return;
            }

            ApplySavedSceneConfigToSelectedEntry(savedSceneConfig);
        }

        /// <summary>
        /// 用途：把保存成功后的场景配置同步回当前选中项，同时尽量保留原始 `SceneConfig` 引用给内联输入框继续复用。
        /// 约束：仅用于当前选中场景的保存回写；如果当前项原本没有配置对象，才允许直接替换为新对象。
        /// 影响：对白等功能在首次保存后继续编辑时，不会再出现输入框仍写旧对象、切换场景后内容回退到旧值的问题。
        /// </summary>
        private void ApplySavedSceneConfigToSelectedEntry(SceneConfig savedSceneConfig)
        {
            if (selectedSceneEntry == null || savedSceneConfig == null)
            {
                return;
            }

            if (selectedSceneEntry.SceneConfig == null)
            {
                selectedSceneEntry.SceneConfig = savedSceneConfig;
                return;
            }

            selectedSceneEntry.SceneConfig.CopyFrom(savedSceneConfig);
        }

        private void UpdateDetailState()
        {
            if (selectedSceneEntry == null)
            {
                selectedSceneTitleText.text = "未选择场景";
                if (copySceneIdButton != null)
                {
                    copySceneIdButton.interactable = false;
                }
                selectedSceneDetailText.text =
                    $"当前排序: {GetSortDisplayText()}\n" +
                    $"搜索关键字: {(string.IsNullOrWhiteSpace(sceneSearchInputField?.text) ? "无" : sceneSearchInputField.text)}\n\n" +
                    "点击右上角‘新建场景’创建场景，或从左侧列表中选择一个已有场景。";
            }
            else
            {
                selectedSceneTitleText.text = selectedSceneEntry.SceneConfig.sceneName;
                if (copySceneIdButton != null)
                {
                    copySceneIdButton.interactable = !string.IsNullOrWhiteSpace(selectedSceneEntry.SceneConfig.sceneId);
                }
                int sceneFeatureCount = selectedSceneEntry.SceneConfig.sceneFeatures != null
                    ? selectedSceneEntry.SceneConfig.sceneFeatures.Count
                    : 0;

                // 详情文本改为简版摘要，避免长路径和长对白导致下方标题被覆盖。
                selectedSceneDetailText.text =
                    $"场景ID: {selectedSceneEntry.SceneConfig.sceneId}\n" +
                    $"功能数量: {sceneFeatureCount}\n" +
                    $"说话角色: {GetDisplayValue(selectedSceneEntry.SceneConfig.dialogueSpeakerName)}\n" +
                    $"对白摘要: {GetDialogueSummary(selectedSceneEntry.SceneConfig)}\n" +
                    $"背景: {GetCompactAssetDisplay(selectedSceneEntry.SceneConfig.backgroundAssetPath)}\n" +
                    $"立绘: {GetCompactAssetDisplay(selectedSceneEntry.SceneConfig.portraitAssetPath)}\n" +
                    $"转场: {TransitionManager.GetDisplayName(selectedSceneEntry.SceneConfig.transitionType)}\n" +
                    $"文件: {Path.GetFileName(selectedSceneEntry.SceneFilePath)}";
            }

            UpdateSortButtonLabels();
            UpdateActionButtons();
        }

        private void UpdateSceneItemStyles()
        {
            for (int i = 0; i < sceneItemViews.Count; i++)
            {
                bool isSelected = selectedSceneEntry != null &&
                                  PathsEqual(sceneItemViews[i].Entry.SceneFilePath, selectedSceneEntry.SceneFilePath);

                Image background = sceneItemViews[i].Button.GetComponent<Image>();
                if (background != null)
                {
                    background.color = isSelected
                        ? new Color(0.24f, 0.47f, 0.78f, 1f)
                        : new Color(0.16f, 0.2f, 0.28f, 0.96f);
                }
            }
        }

        private void UpdateSortButtonLabels()
        {
            SetButtonLabel(sortByNameButton, currentSortMode == SceneSortMode.Name
                ? (sortDescending ? "名称排序 Z-A" : "名称排序 A-Z")
                : "名称排序");
        }

        private void UpdateActionButtons()
        {
            bool hasSelection = selectedSceneEntry != null;
            openSceneConfigButton.interactable = hasSelection;
            deleteSceneButton.interactable = hasSelection;
            if (previewSceneButton != null)
            {
                previewSceneButton.interactable = hasSelection && !string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath);
            }
            if (previewProjectButton != null)
            {
                previewProjectButton.interactable = !string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath);
            }
            if (copySceneIdButton != null)
            {
                copySceneIdButton.interactable = hasSelection
                    && !string.IsNullOrWhiteSpace(selectedSceneEntry?.SceneConfig?.sceneId);
            }
            if (resourceLibraryPanel != null)
            {
                // 用途：资源库入口只依赖当前是否已打开项目，不再受“配置场景”模板按钮的默认禁用状态影响。
                resourceLibraryPanel.SynchronizeOpenButtonState(!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath));
            }
            refreshSceneButton.interactable = true;
            sortByNameButton.interactable = true;
        }

        private void SetButtonLabel(Button button, string text)
        {
            if (button == null)
            {
                return;
            }

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = text;
            }
        }

        // 状态文本默认会同步写控制台；对预期空状态或高频刷新可关闭日志，避免 Play Mode 控制台被正常提示刷满。
        private void ShowStatus(string message, bool isError = false, bool logToConsole = true)
        {
            sceneStatusText.color = isError
                ? new Color(0.96f, 0.45f, 0.45f, 1f)
                : new Color(0.95f, 0.81f, 0.41f, 1f);
            sceneStatusText.text = $"{DateTime.Now:HH:mm:ss}  {message}";

            if (!logToConsole)
            {
                return;
            }

            if (isError)
            {
                Debug.LogError(message, this);
            }
            else
            {
                Debug.Log(message, this);
            }
        }

        private void RunIntegrationTest()
        {
            string originalProjectRootPath = ProjectLoader.CurrentProjectRootPath;
            ToolsConfig originalToolsConfig = CloneToolsConfig(ToolsConfig.Load());
            string testProjectRootPath = string.Empty;
            string createdSceneFilePath = string.Empty;
            string createdSceneFilePathB = string.Empty;
            string referenceFilePath = string.Empty;

            try
            {
                testProjectRootPath = PathManager.Combine(
                    PathManager.TempRootPath,
                    "SceneIntegration",
                    $"SceneProject_{DateTime.Now:yyyyMMdd_HHmmss}");

                if (!TryCreateTemporaryProjectForTest(testProjectRootPath, out ProjectConfig tempProjectConfig,
                        out string projectError))
                {
                    ShowStatus($"场景联调测试失败：创建测试项目失败。{projectError}", true);
                    return;
                }

                if (!projectLoader.TryLoadProject(testProjectRootPath, out _, out string loadError))
                {
                    ShowStatus($"场景联调测试失败：加载测试项目失败。{loadError}", true);
                    return;
                }

                Debug.Log($"[PASS] 加载测试项目成功: {tempProjectConfig.projectName}", this);

                string testSceneName = $"场景配置测试_{DateTime.Now:HHmmss}";
                if (!sceneCreator.TryCreateScene(testProjectRootPath, testSceneName,
                        out SceneCreationResult createResult, out string createError))
                {
                    ShowStatus($"场景联调测试失败：创建场景失败。{createError}", true);
                    return;
                }

                createdSceneFilePath = createResult.SceneFilePath;
                Debug.Log($"[PASS] 创建场景成功: {createdSceneFilePath}", this);

                if (!sceneCreator.TryCreateScene(testProjectRootPath, $"{testSceneName}_第二项",
                        out SceneCreationResult createResultB, out string createErrorB))
                {
                    ShowStatus($"场景联调测试失败：创建第二个场景失败。{createErrorB}", true);
                    return;
                }

                createdSceneFilePathB = createResultB.SceneFilePath;
                Debug.Log($"[PASS] 创建第二个场景成功: {createdSceneFilePathB}", this);
                RefreshSceneList(createdSceneFilePathB);

                SceneConfig configuredScene = createResult.SceneConfig.Clone();
                configuredScene.backgroundAssetPath =
                    PathManager.Combine(testProjectRootPath, "Assets", "Backgrounds", "Forest.png");
                configuredScene.bgmAssetPath =
                    PathManager.Combine(testProjectRootPath, "Assets", "Audio", "BGM", "Theme.ogg");
                configuredScene.portraitAssetPath =
                    PathManager.Combine(testProjectRootPath, "Assets", "Portraits", "Hero.png");
                configuredScene.expressionAssetPath =
                    PathManager.Combine(testProjectRootPath, "Assets", "Portraits", "Hero_Smile.png");
                configuredScene.dialogueSpeakerName = "主角";
                configuredScene.dialogueContent = "这是第一句对白。\n这是第二句对白。";
                configuredScene.transitionType = "Black";
                configuredScene.sceneFeatures = new List<SceneFeatureConfig>
                {
                    new SceneFeatureConfig { featureId = "Dialogue" },
                    new SceneFeatureConfig { featureId = "Background" },
                    new SceneFeatureConfig { featureId = "Portrait" }
                };

                if (!sceneConfigPanel.TrySaveSceneConfig(createdSceneFilePath, configuredScene,
                        out SceneConfig savedSceneConfig, out string saveError))
                {
                    ShowStatus($"场景联调测试失败：保存场景配置失败。{saveError}", true);
                    return;
                }

                if (!FileManager.TryReadJson(createdSceneFilePath, out SceneConfig reloadedSceneConfig) ||
                    reloadedSceneConfig == null)
                {
                    ShowStatus("场景联调测试失败：保存后无法重新读取场景配置。", true);
                    return;
                }

                if (!string.Equals(reloadedSceneConfig.backgroundAssetPath, "Assets/Backgrounds/Forest.png",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedSceneConfig.bgmAssetPath, "Assets/Audio/BGM/Theme.ogg",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedSceneConfig.portraitAssetPath, "Assets/Portraits/Hero.png",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedSceneConfig.expressionAssetPath, "Assets/Portraits/Hero_Smile.png",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedSceneConfig.dialogueSpeakerName, "主角", StringComparison.Ordinal)
                    || !string.Equals(reloadedSceneConfig.dialogueContent, "这是第一句对白。\n这是第二句对白。",
                        StringComparison.Ordinal)
                    || reloadedSceneConfig.sceneFeatures == null
                    || reloadedSceneConfig.sceneFeatures.Count != 3
                    || !string.Equals(reloadedSceneConfig.sceneFeatures[0].featureId, "Dialogue",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedSceneConfig.sceneFeatures[1].featureId, "Background",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedSceneConfig.sceneFeatures[2].featureId, "Portrait",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedSceneConfig.transitionType, "Black", StringComparison.OrdinalIgnoreCase))
                {
                    ShowStatus("场景联调测试失败：场景配置保存结果不正确。", true);
                    return;
                }

                Debug.Log($"[PASS] 场景配置保存成功: {savedSceneConfig.sceneName}", this);

                if (!sceneConfigPanel.TrySaveSceneConfig(createdSceneFilePath, reloadedSceneConfig,
                        out SceneConfig resavedSceneConfig, out string resaveError))
                {
                    ShowStatus($"场景联调测试失败：二次保存场景配置失败。{resaveError}", true);
                    return;
                }

                if (!string.Equals(resavedSceneConfig.backgroundAssetPath, "Assets/Backgrounds/Forest.png",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(resavedSceneConfig.bgmAssetPath, "Assets/Audio/BGM/Theme.ogg",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(resavedSceneConfig.portraitAssetPath, "Assets/Portraits/Hero.png",
                        StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(resavedSceneConfig.expressionAssetPath, "Assets/Portraits/Hero_Smile.png",
                        StringComparison.OrdinalIgnoreCase))
                {
                    ShowStatus("场景联调测试失败：二次保存后相对路径被破坏。", true);
                    return;
                }

                Debug.Log($"[PASS] 场景配置二次保存成功: {resavedSceneConfig.sceneName}", this);

                if (!TryApplyManualSortOrder(new List<string> { createdSceneFilePathB, createdSceneFilePath },
                        out string dragSortError))
                {
                    ShowStatus($"场景联调测试失败：拖拽排序结果保存失败。{dragSortError}", true);
                    return;
                }

                List<SceneEntry> manuallySortedEntries = LoadSceneEntries(testProjectRootPath);
                if (manuallySortedEntries.Count < 2
                    || !PathsEqual(manuallySortedEntries[0].SceneFilePath, createdSceneFilePathB)
                    || !PathsEqual(manuallySortedEntries[1].SceneFilePath, createdSceneFilePath))
                {
                    ShowStatus("场景联调测试失败：手动排序刷新后顺序不正确。", true);
                    return;
                }

                Debug.Log(
                    $"[PASS] 场景手动排序保存成功: {manuallySortedEntries[0].SceneConfig.sceneName} -> {manuallySortedEntries[1].SceneConfig.sceneName}",
                    this);

                referenceFilePath = PathManager.Combine(testProjectRootPath, "Scenario", "Scripts", "Chapter01.txt");
                DirectoryManager.CreateDirectory(Path.GetDirectoryName(referenceFilePath));
                FileManager.WriteAllText(referenceFilePath, $"jump_to_scene={reloadedSceneConfig.sceneId}");

                if (sceneDeleter.TryDeleteScene(reloadedSceneConfig, createdSceneFilePath,
                        out string blockedDeleteError))
                {
                    ShowStatus("场景联调测试失败：存在引用时仍然删除成功。", true);
                    return;
                }

                Debug.Log($"[PASS] 场景引用检查生效: {blockedDeleteError}", this);

                FileManager.DeleteFile(referenceFilePath);
                referenceFilePath = string.Empty;

                if (!sceneDeleter.TryDeleteScene(reloadedSceneConfig, createdSceneFilePath, out string deleteError))
                {
                    ShowStatus($"场景联调测试失败：删除场景失败。{deleteError}", true);
                    return;
                }

                if (FileManager.Exists(createdSceneFilePath))
                {
                    ShowStatus("场景联调测试失败：场景文件删除后仍然存在。", true);
                    return;
                }

                Debug.Log($"[PASS] 删除场景成功: {createdSceneFilePath}", this);
                ShowStatus("场景联调测试通过：新建 → 配置 → 删除流程已完成。");
            }
            catch (Exception exception)
            {
                ShowStatus($"场景联调测试异常：{exception.Message}", true);
                Debug.LogException(exception, this);
            }
            finally
            {
                FileManager.DeleteFile(referenceFilePath);
                FileManager.DeleteFile(createdSceneFilePath);
                FileManager.DeleteFile(createdSceneFilePathB);

                if (DirectoryManager.Exists(testProjectRootPath))
                {
                    DirectoryManager.DeleteDirectory(testProjectRootPath, true);
                }

                FileManager.WriteJson(PathManager.ToolsConfigPath, originalToolsConfig);
                projectLoader.ClearLoadedProject();

                if (!string.IsNullOrWhiteSpace(originalProjectRootPath) &&
                    DirectoryManager.Exists(originalProjectRootPath))
                {
                    projectLoader.TryLoadProject(originalProjectRootPath, out _, out _);
                }

                sceneSearchInputField.text = string.Empty;
                RefreshSceneList();
            }
        }

        private bool TryCreateTemporaryProjectForTest(
            string projectRootPath,
            out ProjectConfig projectConfig,
            out string errorMessage)
        {
            projectConfig = null;
            errorMessage = string.Empty;

            try
            {
                DirectoryManager.CreateDirectory(projectRootPath);
                DirectoryManager.CreateDirectory(PathManager.GetProjectConfigDirectoryByRoot(projectRootPath));
                DirectoryManager.CreateDirectory(PathManager.GetProjectAssetsDirectoryByRoot(projectRootPath));
                DirectoryManager.CreateDirectory(
                    PathManager.Combine(PathManager.GetProjectAssetsDirectoryByRoot(projectRootPath), "Backgrounds"));
                DirectoryManager.CreateDirectory(
                    PathManager.Combine(PathManager.GetProjectAssetsDirectoryByRoot(projectRootPath), "Audio", "BGM"));
                DirectoryManager.CreateDirectory(
                    PathManager.Combine(PathManager.GetProjectAssetsDirectoryByRoot(projectRootPath), "Portraits"));
                DirectoryManager.CreateDirectory(PathManager.GetProjectExportDirectoryByRoot(projectRootPath));
                DirectoryManager.CreateDirectory(PathManager.GetProjectScenarioDirectoryByRoot(projectRootPath));
                DirectoryManager.CreateDirectory(PathManager.GetProjectSceneConfigsDirectoryByRoot(projectRootPath));

                projectConfig = ProjectConfig.CreateNew(
                    $"场景联调项目_{DateTime.Now:HHmmss}",
                    "自动联调",
                    "Blank",
                    1920,
                    1080);

                FileManager.WriteJson(PathManager.GetProjectJsonPathByRoot(projectRootPath), projectConfig);
                return true;
            }
            catch (Exception exception)
            {
                errorMessage = exception.Message;
                return false;
            }
        }

        private ToolsConfig CloneToolsConfig(ToolsConfig source)
        {
            if (source == null)
            {
                return new ToolsConfig();
            }

            string json = JsonHelper.ToJson(source, false);
            return JsonHelper.FromJson<ToolsConfig>(json) ?? new ToolsConfig();
        }

        private void ClearSceneListItems()
        {
            for (int i = sceneListContent.childCount - 1; i >= 0; i--)
            {
                Transform child = sceneListContent.GetChild(i);
                if (child == sceneListItemTemplate.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }
        }

        private void ClearSceneFeatureListItems()
        {
            if (sceneFeatureListContent == null)
            {
                return;
            }

            for (int i = sceneFeatureListContent.childCount - 1; i >= 0; i--)
            {
                Transform child = sceneFeatureListContent.GetChild(i);
                Destroy(child.gameObject);
            }
        }

        private int CompareSceneEntries(SceneEntry left, SceneEntry right)
        {
            int compareResult = 0;
            if (currentSortMode == SceneSortMode.Manual)
            {
                return SceneConfigQuery.CompareByManualOrder(left.SceneConfig, right.SceneConfig);
            }

            if (currentSortMode == SceneSortMode.Name)
            {
                compareResult = string.Compare(
                    left.SceneConfig.sceneName,
                    right.SceneConfig.sceneName,
                    StringComparison.OrdinalIgnoreCase);
            }

            return sortDescending ? -compareResult : compareResult;
        }

        private string GetSelectedSceneFilePath()
        {
            return selectedSceneEntry != null ? selectedSceneEntry.SceneFilePath : string.Empty;
        }

        private string GetDisplayValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "未设置" : value;
        }

        private string GetCompactAssetDisplay(string assetPath)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                return GetDisplayValue(assetPath);
            }

            string normalizedPath = PathManager.NormalizePath(assetPath).Replace('\\', '/');
            int slashIndex = normalizedPath.LastIndexOf('/');
            if (slashIndex < 0 || slashIndex >= normalizedPath.Length - 1)
            {
                return normalizedPath;
            }

            return normalizedPath.Substring(slashIndex + 1);
        }


        // 对白预览用于场景列表简明显示，防止长文本撑爆列表项并保持关键信息可读。
        private string GetDialogueSummary(SceneConfig sceneConfig)
        {
            if (sceneConfig == null || string.IsNullOrWhiteSpace(sceneConfig.dialogueContent))
            {
                return "未设置";
            }

            string normalized = sceneConfig.dialogueContent
                .Replace("\r\n", "\n")
                .Replace("\r", "\n");
            string firstLine = normalized.Split('\n')[0].Trim();
            if (string.IsNullOrWhiteSpace(firstLine))
            {
                return "未设置";
            }

            const int maxLength = 20;
            string preview = firstLine.Length > maxLength
                ? $"{firstLine.Substring(0, maxLength)}..."
                : firstLine;

            return preview;
        }

        private string GetSortDisplayText()
        {
            if (currentSortMode == SceneSortMode.Manual)
            {
                return "手动拖拽排序";
            }

            return sortDescending ? "名称 Z-A" : "名称 A-Z";
        }

        private bool PathsEqual(string left, string right)
        {
            return string.Equals(
                PathManager.NormalizePath(left),
                PathManager.NormalizePath(right),
                StringComparison.OrdinalIgnoreCase);
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到场景列表节点: {path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"节点缺少组件 {typeof(T).Name}: {path}");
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

        private enum SceneSortMode
        {
            Manual,
            Name
        }

        private sealed class SceneEntry
        {
            public string SceneFilePath;
            public SceneConfig SceneConfig;
        }

        private sealed class SceneItemView
        {
            public Button Button;
            public SceneEntry Entry;
            public SceneListItemDragHandler DragHandler;
        }

        private sealed class SceneFeatureItemView
        {
            public Button Button;
            public string FeatureId;
            public SceneFeatureItemDragHandler DragHandler;
        }

        private bool CanStartManualDrag(SceneListItemDragHandler dragHandler)
        {
            if (dragHandler == null)
            {
                return false;
            }

            if (sceneItemViews.Count <= 1)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(sceneSearchInputField.text))
            {
                ShowStatus("搜索过滤状态下不能拖拽排序，请先清空搜索框。", true);
                return false;
            }

            if (string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath))
            {
                ShowStatus("当前未打开项目，无法拖拽排序。", true);
                return false;
            }

            return true;
        }

        private RectTransform CreateDragPlaceholder(SceneListItemDragHandler dragHandler)
        {
            GameObject placeholderObject =
                new GameObject("SceneDragPlaceholder", typeof(RectTransform), typeof(LayoutElement));
            RectTransform placeholderRectTransform = placeholderObject.GetComponent<RectTransform>();
            placeholderRectTransform.SetParent(sceneListContent, false);

            LayoutElement layoutElement = placeholderObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = dragHandler.ItemLayoutElement.preferredHeight > 0f
                ? dragHandler.ItemLayoutElement.preferredHeight
                : Mathf.Max(64f, dragHandler.ItemRectTransform.rect.height);
            layoutElement.flexibleWidth = 1f;
            return placeholderRectTransform;
        }

        private void UpdateDraggedItemPosition(SceneListItemDragHandler dragHandler, PointerEventData eventData)
        {
            if (dragHandler == null || canvasRoot == null)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    canvasRoot,
                    eventData.position,
                    eventData.pressEventCamera,
                    out Vector3 worldPosition))
            {
                dragHandler.ItemRectTransform.position = worldPosition;
            }
        }

        // 占位索引必须基于拖拽开始时缓存的静态槽位计算，不能直接读当前实时布局，否则会因列表重排而出现抖动。
        private void UpdateDragPlaceholderPosition(PointerEventData eventData)
        {
            if (dragPlaceholder == null)
            {
                return;
            }

            int slotIndex = dragSlotCenterYs.Count;
            for (int i = 0; i < dragSlotCenterYs.Count; i++)
            {
                if (eventData.position.y >= dragSlotCenterYs[i])
                {
                    slotIndex = i;
                    break;
                }
            }

            int targetSiblingIndex = dragContentBaseSiblingIndex + slotIndex;
            if (dragPlaceholder.GetSiblingIndex() != targetSiblingIndex)
            {
                dragPlaceholder.SetSiblingIndex(targetSiblingIndex);
            }
        }

        private bool CanStartFeatureDrag(SceneFeatureItemDragHandler dragHandler)
        {
            if (dragHandler == null || selectedSceneEntry == null)
            {
                return false;
            }

            return sceneFeatureItemViews.Count > 1;
        }

        private RectTransform CreateFeatureDragPlaceholder(SceneFeatureItemDragHandler dragHandler)
        {
            GameObject placeholderObject = new GameObject("SceneFeatureDragPlaceholder", typeof(RectTransform),
                typeof(LayoutElement));
            RectTransform placeholderRectTransform = placeholderObject.GetComponent<RectTransform>();
            placeholderRectTransform.SetParent(sceneFeatureListContent, false);

            LayoutElement layoutElement = placeholderObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = dragHandler.ItemLayoutElement.preferredHeight > 0f
                ? dragHandler.ItemLayoutElement.preferredHeight
                : Mathf.Max(52f, dragHandler.ItemRectTransform.rect.height);
            layoutElement.flexibleWidth = 1f;
            return placeholderRectTransform;
        }

        private void UpdateDraggedFeatureItemPosition(SceneFeatureItemDragHandler dragHandler,
            PointerEventData eventData)
        {
            if (dragHandler == null || canvasRoot == null)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    canvasRoot,
                    eventData.position,
                    eventData.pressEventCamera,
                    out Vector3 worldPosition))
            {
                dragHandler.ItemRectTransform.position = worldPosition;
            }
        }

        // 功能列表占位索引同样使用“拖拽开始时缓存槽位”规则，保证拖拽过程中不抖动。
        private void UpdateFeatureDragPlaceholderPosition(PointerEventData eventData)
        {
            if (featureDragPlaceholder == null)
            {
                return;
            }

            int slotIndex = featureDragSlotCenterYs.Count;
            for (int i = 0; i < featureDragSlotCenterYs.Count; i++)
            {
                if (eventData.position.y >= featureDragSlotCenterYs[i])
                {
                    slotIndex = i;
                    break;
                }
            }

            int targetSiblingIndex = featureDragContentBaseSiblingIndex + slotIndex;
            if (featureDragPlaceholder.GetSiblingIndex() != targetSiblingIndex)
            {
                featureDragPlaceholder.SetSiblingIndex(targetSiblingIndex);
            }
        }

        // 功能排序一旦拖拽结束就立即回写场景配置，确保“所见即执行顺序”。
        private void CommitSceneFeatureOrder()
        {
            if (selectedSceneEntry == null || selectedSceneEntry.SceneConfig == null)
            {
                return;
            }

            List<string> orderedFeatureIds = GetVisibleFeatureIdsInCurrentOrder();
            if (orderedFeatureIds.Count == 0)
            {
                return;
            }

            Dictionary<string, SceneFeatureConfig> featureLookup =
                new Dictionary<string, SceneFeatureConfig>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < selectedSceneEntry.SceneConfig.sceneFeatures.Count; i++)
            {
                SceneFeatureConfig featureConfig = selectedSceneEntry.SceneConfig.sceneFeatures[i];
                if (featureConfig == null)
                {
                    continue;
                }

                string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
                if (!string.IsNullOrWhiteSpace(normalizedFeatureId))
                {
                    SceneFeatureConfig clonedFeatureConfig = featureConfig.Clone();
                    clonedFeatureConfig.featureId = normalizedFeatureId;
                    featureLookup[normalizedFeatureId] = clonedFeatureConfig;
                }
            }

            List<SceneFeatureConfig> reorderedFeatures = new List<SceneFeatureConfig>();
            for (int i = 0; i < orderedFeatureIds.Count; i++)
            {
                if (featureLookup.TryGetValue(orderedFeatureIds[i], out SceneFeatureConfig featureConfig))
                {
                    // 拖拽完成后同步写回顺序字段，保证运行时按当前列表顺序稳定执行。
                    featureConfig.executionOrder = i;
                    reorderedFeatures.Add(featureConfig);
                }
            }

            selectedSceneEntry.SceneConfig.sceneFeatures = reorderedFeatures;
            selectedSceneEntry.SceneConfig.MarkUpdated();
            FileManager.WriteJson(selectedSceneEntry.SceneFilePath, selectedSceneEntry.SceneConfig);
            RefreshSceneFeatureList();
            ShowStatus($"功能顺序已更新，共 {reorderedFeatures.Count} 项。", logToConsole: false);
        }

        private List<string> GetVisibleFeatureIdsInCurrentOrder()
        {
            List<string> orderedFeatureIds = new List<string>();
            for (int i = 0; i < sceneFeatureListContent.childCount; i++)
            {
                Transform child = sceneFeatureListContent.GetChild(i);
                if (child == featureDragPlaceholder)
                {
                    continue;
                }

                SceneFeatureItemDragHandler dragHandler = child.GetComponent<SceneFeatureItemDragHandler>();
                if (dragHandler == null || string.IsNullOrWhiteSpace(dragHandler.FeatureId))
                {
                    continue;
                }

                orderedFeatureIds.Add(dragHandler.FeatureId);
            }

            return orderedFeatureIds;
        }

        // 拖拽结束后统一把当前可见顺序写回 sortOrder，并切回手动排序模式，确保刷新后顺序稳定一致。
        private void CommitManualSortOrder(string preferredSelectionPath)
        {
            List<string> orderedSceneFilePaths = GetVisibleSceneFilePathsInCurrentOrder();
            if (!TryApplyManualSortOrder(orderedSceneFilePaths, out string errorMessage))
            {
                ShowStatus(errorMessage, true);
                RefreshSceneList(preferredSelectionPath);
                return;
            }

            currentSortMode = SceneSortMode.Manual;
            sortDescending = false;
            RefreshSceneList(preferredSelectionPath);
            ShowStatus("场景顺序已更新，可继续拖拽调整。");
        }

        private List<string> GetVisibleSceneFilePathsInCurrentOrder()
        {
            List<string> orderedPaths = new List<string>();

            for (int i = 0; i < sceneListContent.childCount; i++)
            {
                Transform child = sceneListContent.GetChild(i);
                if (child == sceneListItemTemplate.transform || child == dragPlaceholder)
                {
                    continue;
                }

                SceneListItemDragHandler dragHandler = child.GetComponent<SceneListItemDragHandler>();
                if (dragHandler == null || string.IsNullOrWhiteSpace(dragHandler.SceneFilePath))
                {
                    continue;
                }

                orderedPaths.Add(dragHandler.SceneFilePath);
            }

            return orderedPaths;
        }

        // 只按当前列表可见顺序回写场景排序值，避免搜索过滤或局部操作误伤未展示的场景文件。
        private bool TryApplyManualSortOrder(IReadOnlyList<string> orderedSceneFilePaths, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (orderedSceneFilePaths == null || orderedSceneFilePaths.Count == 0)
            {
                errorMessage = "当前没有可写入的场景顺序。";
                return false;
            }

            Dictionary<string, SceneEntry> entryLookup =
                new Dictionary<string, SceneEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sceneItemViews.Count; i++)
            {
                if (sceneItemViews[i]?.Entry == null)
                {
                    continue;
                }

                entryLookup[PathManager.NormalizePath(sceneItemViews[i].Entry.SceneFilePath)] = sceneItemViews[i].Entry;
            }

            try
            {
                for (int i = 0; i < orderedSceneFilePaths.Count; i++)
                {
                    string normalizedPath = PathManager.NormalizePath(orderedSceneFilePaths[i]);
                    if (!entryLookup.TryGetValue(normalizedPath, out SceneEntry entry))
                    {
                        continue;
                    }

                    entry.SceneConfig.sortOrder = i;
                    entry.SceneConfig.MarkUpdated();
                    FileManager.WriteJson(entry.SceneFilePath, entry.SceneConfig);
                }

                currentSortMode = SceneSortMode.Manual;
                sortDescending = false;
                return true;
            }
            catch (Exception exception)
            {
                errorMessage = $"保存场景排序失败: {exception.Message}";
                return false;
            }
        }

        // 开始拖拽时先冻结一份槽位中心线，后续判定都以这组阈值为准，避免占位插入后把阈值本身顶来顶去。
        private void CacheDragSlotCenters(SceneListItemDragHandler dragHandler)
        {
            dragSlotCenterYs.Clear();
            dragContentBaseSiblingIndex = sceneListItemTemplate.transform.GetSiblingIndex() + 1;

            for (int i = 0; i < sceneListContent.childCount; i++)
            {
                Transform child = sceneListContent.GetChild(i);
                if (child == sceneListItemTemplate.transform || child == dragHandler.transform)
                {
                    continue;
                }

                RectTransform childRectTransform = child as RectTransform;
                if (childRectTransform == null)
                {
                    continue;
                }

                Vector3[] corners = new Vector3[4];
                childRectTransform.GetWorldCorners(corners);
                dragSlotCenterYs.Add((corners[0].y + corners[1].y) * 0.5f);
            }
        }

        private void CacheFeatureDragSlotCenters(SceneFeatureItemDragHandler dragHandler)
        {
            featureDragSlotCenterYs.Clear();
            // 功能列表已无模板保留位，拖拽占位索引直接从内容容器第 0 个可见子项开始计算。
            featureDragContentBaseSiblingIndex = 0;

            for (int i = 0; i < sceneFeatureListContent.childCount; i++)
            {
                Transform child = sceneFeatureListContent.GetChild(i);
                if (child == dragHandler.transform)
                {
                    continue;
                }

                RectTransform childRectTransform = child as RectTransform;
                if (childRectTransform == null)
                {
                    continue;
                }

                Vector3[] corners = new Vector3[4];
                childRectTransform.GetWorldCorners(corners);
                featureDragSlotCenterYs.Add((corners[0].y + corners[1].y) * 0.5f);
            }
        }
    }
}
