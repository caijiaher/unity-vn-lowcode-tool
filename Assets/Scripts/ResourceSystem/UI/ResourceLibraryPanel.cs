using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Characters.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;

namespace VisualNovelTool.Runtime.ResourceManagement.UI
{
    /// <summary>
    /// 资源库主面板。
    /// 用途：承接项目资源浏览、搜索、导入、预览和删除主流程，并复用场景中的固定 UGUI 节点。
    /// 约束：不在运行时动态拼整套资源库界面，只允许复用模板项和固定按钮节点。
    /// </summary>
    public sealed class ResourceLibraryPanel : MonoBehaviour
    {
        private RectTransform resourceRoot;
        private RectTransform sceneManagementRoot;
        private Text workspaceTitleText;
        private Text workspaceInfoText;
        private Text resourceListTitleText;
        private InputField searchInputField;
        private ScrollRect resourceListScrollRect;
        private RectTransform typeTabsRoot;
        private Button typeTabTemplate;
        private RectTransform listContent;
        private Button resourceItemTemplate;
        private Text selectedResourceTitleText;
        private Text selectedResourceDetailText;
        private RawImage previewRawImage;
        private Image previewImage;
        private Text previewStatusText;
        private Text referenceSummaryText;
        private Text resourceStatusText;
        private Button backButton;
        private Button importButton;
        private Button refreshButton;
        private Button previewButton;
        private Button deleteButton;
        private Button openResourceLibraryButton;

        // 用途：资源库底层逻辑统一收口到普通 C# 服务，避免把文件系统操作塞进 MonoBehaviour。
        private readonly ResourceScanner resourceScanner = new ResourceScanner();
        private readonly ResourceReferenceScanner referenceScanner = new ResourceReferenceScanner();
        private readonly ResourceImporter resourceImporter = new ResourceImporter();
        private readonly ResourceDeletionService resourceDeletionService = new ResourceDeletionService();
        private readonly SpritePreviewer spritePreviewer = new SpritePreviewer();
        private readonly Dictionary<string, ResourceReferenceInfo> referenceInfos =
            new Dictionary<string, ResourceReferenceInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ResourceEntry> allResources = new List<ResourceEntry>();
        private readonly List<ResourceEntry> filteredResources = new List<ResourceEntry>();
        private readonly List<ResourceItemView> resourceItemViews = new List<ResourceItemView>();
        private readonly List<ResourceTabView> resourceTabViews = new List<ResourceTabView>();
        // 用途：限定允许读取文本摘要的扩展名，避免把二进制资源误当成文本预览。
        private readonly HashSet<string> textPreviewExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "txt",
            "json",
            "md",
            "csv",
            "xml",
            "yaml",
            "yml",
            "log"
        };

        private ResourceEntry selectedEntry;
        private AudioSource previewAudioSource;
        private Coroutine previewAudioCoroutine;
        // 用途：记录当前正在试听的音频资源路径，供按钮文案和预览状态判断复用。
        private string previewingAudioStoredPath = string.Empty;
        private ResourceTypeFilter activeTypeFilter = ResourceTypeFilter.All;
        private ResourceTypeFilter cachedTypeFilter = ResourceTypeFilter.All;
        private string cachedWorkspaceTitle = string.Empty;
        private string cachedWorkspaceInfo = string.Empty;
        private string cachedProjectRootPath = string.Empty;
        private string cachedSearchKeyword = string.Empty;
        private string cachedSelectedResourcePath = string.Empty;
        private float cachedResourceListScrollPosition = 1f;
        private bool initialized;

        // 用途：限制文本预览摘要长度，避免长文本直接把详情区状态文本挤爆。
        private const int TextPreviewCharacterLimit = 420;

        public void Initialize()
        {
            if (initialized)
            {
                return;
            }

            CacheUiReferences();
            RegisterEvents();
            PrepareRuntimeUiState();
            BuildTypeTabs();
            EnsureOpenResourceLibraryButton();
            initialized = true;
        }

        /// <summary>
        /// 用途：同步工作区“资源库”入口按钮的可点击状态，避免它继承模板按钮的禁用状态后一直不可点击。
        /// 约束：这里只更新入口按钮交互状态，不负责切换界面或刷新资源列表。
        /// 影响：场景管理面板在项目打开、关闭或刷新按钮状态后，都能稳定更新“资源库”按钮。
        /// </summary>
        public void SynchronizeOpenButtonState(bool hasProjectOpen)
        {
            if (openResourceLibraryButton == null)
            {
                return;
            }

            openResourceLibraryButton.interactable = hasProjectOpen;
        }

        /// <summary>
        /// 用途：在项目切换或关闭时统一收口资源库状态，避免旧项目的筛选结果、资源选中项和界面模式残留到新项目。
        /// 约束：这里只处理资源库自己的上下文，不接管场景列表的刷新与选择逻辑。
        /// 影响：项目关闭时资源库会自动退回场景管理；项目切换后会以干净状态重新进入资源库。
        /// </summary>
        public void HandleProjectContextChanged(string projectRootPath)
        {
            string normalizedProjectRootPath = NormalizeProjectRootPath(projectRootPath);
            bool projectChanged = !string.Equals(cachedProjectRootPath, normalizedProjectRootPath, StringComparison.OrdinalIgnoreCase);

            SynchronizeOpenButtonState(!string.IsNullOrWhiteSpace(normalizedProjectRootPath));
            if (!projectChanged)
            {
                return;
            }

            bool wasVisible = resourceRoot != null && resourceRoot.gameObject.activeSelf;
            ResetBrowseState(normalizedProjectRootPath);
            StopAudioPreview();
            if (wasVisible)
            {
                resourceRoot.gameObject.SetActive(false);
                if (sceneManagementRoot != null)
                {
                    sceneManagementRoot.gameObject.SetActive(true);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(sceneManagementRoot);
                }

                if (workspaceTitleText != null && !string.IsNullOrWhiteSpace(cachedWorkspaceTitle))
                {
                    workspaceTitleText.text = cachedWorkspaceTitle;
                }

                if (workspaceInfoText != null && !string.IsNullOrWhiteSpace(cachedWorkspaceInfo))
                {
                    workspaceInfoText.text = cachedWorkspaceInfo;
                }
            }

            UpdateDetailState();
            UpdateActionButtons();
        }

        /// <summary>
        /// 用途：场景加载后立即完成资源库初始化，确保“资源库”入口按钮在用户进入场景管理界面前就已创建。
        /// 约束：这里只做幂等初始化，不直接刷新资源列表，避免在未打开项目时制造额外文件扫描。
        /// 影响：修复资源库按钮因组件挂载后未主动初始化而消失的问题。
        /// </summary>
        private void Start()
        {
            Initialize();
            HandleProjectContextChanged(ProjectLoader.CurrentProjectRootPath);
        }

        /// <summary>
        /// 用途：为资源库主界面补统一的快捷退出入口，降低创作者在资源管理和场景管理之间切换的操作成本。
        /// 约束：只有资源库主界面实际显示时才响应 `Esc`，避免误伤其他弹层或工作区输入。
        /// 影响：创作者在资源库内按 `Esc` 时，会直接回到先前的场景管理界面。
        /// </summary>
        private void Update()
        {
            if (resourceRoot == null || !resourceRoot.gameObject.activeInHierarchy)
            {
                return;
            }

            TryHandleCompletedAudioPreview();

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Hide();
            }
        }

        private void OnDestroy()
        {
            spritePreviewer.Release();
            StopAudioPreview();
            ClearResourceItemVisuals();
        }

        /// <summary>
        /// 用途：显示资源库主界面并刷新当前项目资源。
        /// 影响：只切换工作区显示，不修改场景管理数据。
        /// </summary>
        public void Show()
        {
            Initialize();
            string projectRootPath = NormalizeProjectRootPath(ProjectLoader.CurrentProjectRootPath);
            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                ShowStatus("请先打开项目，再进入资源库。", true);
                return;
            }

            if (!string.Equals(cachedProjectRootPath, projectRootPath, StringComparison.OrdinalIgnoreCase))
            {
                ResetBrowseState(projectRootPath);
            }

            CacheWorkspaceTexts();
            if (sceneManagementRoot != null)
            {
                sceneManagementRoot.gameObject.SetActive(false);
            }

            resourceRoot.gameObject.SetActive(true);
            AlignResourceRootToWorkspace();
            resourceRoot.SetAsLastSibling();
            if (workspaceTitleText != null)
            {
                workspaceTitleText.text = "资源库";
            }

            if (workspaceInfoText != null)
            {
                workspaceInfoText.text = "浏览、导入并管理当前项目中的图片、音频与其他资源。";
            }

            ApplyCachedBrowseState();
            UpdateTabStates();
            RefreshResources(cachedSelectedResourcePath);
            RestoreBrowseStateAfterRefresh();
        }

        /// <summary>
        /// 用途：关闭资源库并恢复场景管理区显示。
        /// </summary>
        public void Hide()
        {
            CaptureBrowseState();
            resourceRoot.gameObject.SetActive(false);
            if (sceneManagementRoot != null)
            {
                sceneManagementRoot.gameObject.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate(sceneManagementRoot);
            }

            if (workspaceTitleText != null && !string.IsNullOrWhiteSpace(cachedWorkspaceTitle))
            {
                workspaceTitleText.text = cachedWorkspaceTitle;
            }

            if (workspaceInfoText != null && !string.IsNullOrWhiteSpace(cachedWorkspaceInfo))
            {
                workspaceInfoText.text = cachedWorkspaceInfo;
            }

            StopAudioPreview();
        }

        private void CacheUiReferences()
        {
            resourceRoot = ResourceUiUtility.RequireChild<RectTransform>(transform, "WorkspaceRoot/ResourceManagementRoot", "资源库");
            sceneManagementRoot = ResourceUiUtility.TryRequireChild<RectTransform>(transform, "WorkspaceRoot/SceneManagementRoot");
            workspaceTitleText = ResourceUiUtility.TryRequireChild<Text>(transform, "WorkspaceRoot/WorkspaceTitleText");
            workspaceInfoText = ResourceUiUtility.TryRequireChild<Text>(transform, "WorkspaceRoot/WorkspaceInfoText");
            resourceListTitleText = ResourceUiUtility.RequireChild<Text>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/ResourceListTitleText", "资源库");
            searchInputField = ResourceUiUtility.RequireChild<InputField>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/ResourceSearchInputField", "资源库");
            resourceListScrollRect = ResourceUiUtility.RequireChild<ScrollRect>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/ResourceListScrollView", "资源库");
            typeTabsRoot = ResourceUiUtility.RequireChild<RectTransform>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/TypeTabsRoot", "资源库");
            typeTabTemplate = ResourceUiUtility.RequireChild<Button>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/TypeTabsRoot/TypeTabButtonTemplate", "资源库");
            listContent = ResourceUiUtility.RequireChild<RectTransform>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/ResourceListScrollView/Viewport/Content", "资源库");
            resourceItemTemplate = ResourceUiUtility.RequireChildFromCandidates<Button>(
                transform,
                "资源库",
                "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/ResourceListScrollView/Viewport/Content/ResourceItemTemplate",
                "WorkspaceRoot/ResourceManagementRoot/ResourceListSection/ResourceListScrollView/Viewport/Content/SceneListItemTemplate");
            selectedResourceTitleText = ResourceUiUtility.RequireChild<Text>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/SelectedResourceTitleText", "资源库");
            selectedResourceDetailText = ResourceUiUtility.RequireChild<Text>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/SelectedResourceDetailText", "资源库");
            previewRawImage = ResourceUiUtility.TryRequireChild<RawImage>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/PreviewRawImage");
            previewImage = ResourceUiUtility.TryRequireChild<Image>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/PreviewImage");
            previewStatusText = ResourceUiUtility.TryRequireChild<Text>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/PreviewStatusText");
            referenceSummaryText = ResourceUiUtility.RequireChild<Text>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/ReferenceSummaryText", "资源库");
            resourceStatusText = ResourceUiUtility.RequireChild<Text>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/ResourceStatusText", "资源库");
            backButton = ResourceUiUtility.RequireChild<Button>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/ResourceActionButtonsRoot/BackToSceneButton", "资源库");
            importButton = ResourceUiUtility.RequireChild<Button>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/ResourceActionButtonsRoot/ImportResourceButton", "资源库");
            refreshButton = ResourceUiUtility.RequireChild<Button>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/ResourceActionButtonsRoot/RefreshResourceButton", "资源库");
            previewButton = ResourceUiUtility.RequireChild<Button>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/ResourceActionButtonsRoot/PreviewActionButton", "资源库");
            deleteButton = ResourceUiUtility.RequireChild<Button>(transform, "WorkspaceRoot/ResourceManagementRoot/ResourceDetailSection/ResourceActionButtonsRoot/DeleteResourceButton", "资源库");

            previewAudioSource = GetComponent<AudioSource>();
            if (previewAudioSource == null)
            {
                previewAudioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        private void RegisterEvents()
        {
            searchInputField.onValueChanged.RemoveAllListeners();
            searchInputField.onValueChanged.AddListener(_ => ApplyFilters(true));

            backButton.onClick.RemoveAllListeners();
            backButton.onClick.AddListener(Hide);
            importButton.onClick.RemoveAllListeners();
            importButton.onClick.AddListener(HandleImportClicked);
            refreshButton.onClick.RemoveAllListeners();
            refreshButton.onClick.AddListener(() => RefreshResources(selectedEntry != null ? selectedEntry.storedPath : string.Empty));
            previewButton.onClick.RemoveAllListeners();
            previewButton.onClick.AddListener(HandlePreviewClicked);
            deleteButton.onClick.RemoveAllListeners();
            deleteButton.onClick.AddListener(HandleDeleteClicked);
        }

        private void PrepareRuntimeUiState()
        {
            LayoutElement layoutElement = resourceRoot.GetComponent<LayoutElement>() ?? resourceRoot.gameObject.AddComponent<LayoutElement>();
            layoutElement.ignoreLayout = true;
            AlignResourceRootToWorkspace();

            resourceRoot.gameObject.SetActive(false);
            typeTabTemplate.gameObject.SetActive(false);
            resourceItemTemplate.gameObject.SetActive(false);
            NormalizePreviewDisplayNode();
            spritePreviewer.Initialize(previewRawImage, previewImage, previewStatusText, 512);
            resourceListTitleText.text = "资源列表";
            ResourceUiUtility.SetButtonLabel(backButton, "返回场景");
            ResourceUiUtility.SetButtonLabel(importButton, "导入资源");
            ResourceUiUtility.SetButtonLabel(refreshButton, "刷新资源");
            ResourceUiUtility.SetButtonLabel(previewButton, "预览/播放");
            ResourceUiUtility.SetButtonLabel(deleteButton, "删除资源");
            NormalizeResourceLibraryLayout();
            UpdateDetailState();
            UpdateActionButtons();
        }

        /// <summary>
        /// 用途：把资源库里的图片预览节点统一收敛为“纯展示图片”，避免它继续继承旧按钮模板的颜色、交互和拉伸方式。
        /// 约束：这里只在运行时修正固定 UGUI 节点，不修改场景序列化资源，也不额外创建新的预览控件。
        /// 影响：图片预览会按原始宽高比缩放显示，且不会再表现成可点击按钮或残留按钮文字。
        /// </summary>
        private void NormalizePreviewDisplayNode()
        {
            if (previewRawImage != null)
            {
                previewRawImage.raycastTarget = false;
                previewRawImage.color = new Color(1f, 1f, 1f, 0f);
            }

            if (previewImage == null)
            {
                return;
            }

            // 预览图节点历史上复用了按钮模板，这里显式禁用 Selectable，避免高亮/按下态继续污染图片颜色。
            Selectable previewSelectable = previewImage.GetComponent<Selectable>();
            if (previewSelectable != null)
            {
                previewSelectable.enabled = false;
            }

            previewImage.sprite = null;
            previewImage.overrideSprite = null;
            previewImage.type = Image.Type.Simple;
            previewImage.preserveAspect = true;
            previewImage.raycastTarget = false;
            previewImage.color = new Color(1f, 1f, 1f, 0f);

            RectTransform previewRect = previewImage.rectTransform;
            if (previewRect != null)
            {
                // 预览节点需要吃满详情区预览槽位，再由 preserveAspect 决定最终显示尺寸，避免沿用按钮模板的局部尺寸。
                previewRect.anchorMin = Vector2.zero;
                previewRect.anchorMax = Vector2.one;
                previewRect.pivot = new Vector2(0.5f, 0.5f);
                previewRect.anchoredPosition = Vector2.zero;
                previewRect.offsetMin = Vector2.zero;
                previewRect.offsetMax = Vector2.zero;
                previewRect.localScale = Vector3.one;
                previewRect.localRotation = Quaternion.identity;
            }

            // 按钮模板经常会残留一个“Text (Legacy)”子节点，这里统一隐藏，避免压住真实预览图。
            for (int childIndex = 0; childIndex < previewImage.transform.childCount; childIndex++)
            {
                Transform child = previewImage.transform.GetChild(childIndex);
                if (child != null)
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// 用途：让资源库主界面直接复用场景管理区已经验证过的工作区内容布局，避免资源库单独漂移到错误位置。
        /// 约束：优先复制 `SceneManagementRoot` 的 RectTransform 参数；若场景管理区不存在，再回退为工作区内边距拉伸。
        /// 影响：点击“资源库”后，`ResourceManagementRoot` 会和场景管理区占用同一块内容区域，列表与详情区布局更稳定。
        /// </summary>
        private void AlignResourceRootToWorkspace()
        {
            if (resourceRoot == null)
            {
                return;
            }

            if (sceneManagementRoot != null)
            {
                resourceRoot.anchorMin = sceneManagementRoot.anchorMin;
                resourceRoot.anchorMax = sceneManagementRoot.anchorMax;
                resourceRoot.pivot = sceneManagementRoot.pivot;
                resourceRoot.anchoredPosition = sceneManagementRoot.anchoredPosition;
                resourceRoot.sizeDelta = sceneManagementRoot.sizeDelta;
                resourceRoot.offsetMin = sceneManagementRoot.offsetMin;
                resourceRoot.offsetMax = sceneManagementRoot.offsetMax;
                resourceRoot.localScale = sceneManagementRoot.localScale;
                resourceRoot.localRotation = sceneManagementRoot.localRotation;

                HorizontalLayoutGroup sourceLayout = sceneManagementRoot.GetComponent<HorizontalLayoutGroup>();
                HorizontalLayoutGroup targetLayout = resourceRoot.GetComponent<HorizontalLayoutGroup>();
                if (sourceLayout != null && targetLayout != null)
                {
                    targetLayout.spacing = sourceLayout.spacing;
                    targetLayout.padding = sourceLayout.padding;
                    targetLayout.childAlignment = sourceLayout.childAlignment;
                    targetLayout.childControlWidth = sourceLayout.childControlWidth;
                    targetLayout.childControlHeight = sourceLayout.childControlHeight;
                    targetLayout.childForceExpandWidth = sourceLayout.childForceExpandWidth;
                    targetLayout.childForceExpandHeight = sourceLayout.childForceExpandHeight;
                    targetLayout.childScaleWidth = sourceLayout.childScaleWidth;
                    targetLayout.childScaleHeight = sourceLayout.childScaleHeight;
                }
            }
            else
            {
                resourceRoot.anchorMin = Vector2.zero;
                resourceRoot.anchorMax = Vector2.one;
                resourceRoot.pivot = new Vector2(0.5f, 0.5f);
                resourceRoot.anchoredPosition = Vector2.zero;
                resourceRoot.offsetMin = new Vector2(32f, 32f);
                resourceRoot.offsetMax = new Vector2(-32f, -32f);
                resourceRoot.sizeDelta = Vector2.zero;
                resourceRoot.localScale = Vector3.one;
                resourceRoot.localRotation = Quaternion.identity;
            }

            NormalizeResourceLibraryLayout();
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(resourceRoot);
        }

        /// <summary>
        /// 用途：统一收敛资源库主界面的左右分栏、标题区、筛选区、预览区和底部按钮区布局，避免继续继承旧场景节点里已经失真的高度和顺序。
        /// 约束：这里只调整固定 UGUI 节点的顺序和 LayoutElement，不额外创建新的基础界面节点。
        /// 影响：资源库打开后会稳定呈现“左侧筛选列表 + 右侧详情预览”的结构，列表滚动区和预览区能拿到合理可视高度。
        /// </summary>
        private void NormalizeResourceLibraryLayout()
        {
            NormalizeResourceListLayout();
            NormalizeResourceDetailLayout();
        }

        /// <summary>
        /// 用途：把资源库左栏固定为“标题 -> 搜索 -> 分类标签 -> 滚动列表”的单一路径，避免标签区跑到列表底部或挤占滚动区高度。
        /// 约束：标签区保持单行，不允许继续使用旧模板里失真的高高度布局。
        /// 影响：资源库左栏视觉顺序稳定，资源列表滚动区会重新拿回主要高度。
        /// </summary>
        private void NormalizeResourceListLayout()
        {
            SetSiblingIndex(resourceListTitleText != null ? resourceListTitleText.transform : null, 0);
            SetSiblingIndex(searchInputField != null ? searchInputField.transform : null, 1);
            SetSiblingIndex(typeTabsRoot, 2);
            SetSiblingIndex(resourceListScrollRect != null ? resourceListScrollRect.transform : null, 3);

            SetFixedBlockHeight(resourceListTitleText, 34f);
            SetFixedBlockHeight(searchInputField, 42f);
            SetFixedBlockHeight(typeTabsRoot, 42f);
            SetFlexibleBlock(resourceListScrollRect, 160f);

            if (typeTabsRoot != null)
            {
                HorizontalLayoutGroup typeTabsLayout = typeTabsRoot.GetComponent<HorizontalLayoutGroup>();
                if (typeTabsLayout != null)
                {
                    typeTabsLayout.spacing = 8f;
                    typeTabsLayout.childAlignment = TextAnchor.MiddleLeft;
                    typeTabsLayout.childControlWidth = true;
                    typeTabsLayout.childControlHeight = true;
                    typeTabsLayout.childForceExpandWidth = false;
                    typeTabsLayout.childForceExpandHeight = false;
                }
            }

            for (int i = 0; i < resourceTabViews.Count; i++)
            {
                Button tabButton = resourceTabViews[i].Button;
                if (tabButton == null)
                {
                    continue;
                }

                LayoutElement tabLayout = EnsureLayoutElement(tabButton);
                tabLayout.minWidth = 96f;
                tabLayout.preferredWidth = 108f;
                tabLayout.flexibleWidth = 0f;
                tabLayout.minHeight = 36f;
                tabLayout.preferredHeight = 36f;
                tabLayout.flexibleHeight = 0f;
            }
        }

        /// <summary>
        /// 用途：把资源库右栏固定为“标题摘要 -> 预览 -> 引用摘要 -> 状态 -> 按钮区”的详情阅读节奏，避免旧 LayoutElement 把普通文本块撑成整屏高度。
        /// 约束：预览区负责吃掉详情栏剩余高度，文本块保持固定或小范围高度，底部按钮区维持两行以内。
        /// 影响：资源详情区会更接近场景详情区的阅读密度，图片预览和资源操作入口更容易定位。
        /// </summary>
        private void NormalizeResourceDetailLayout()
        {
            SetSiblingIndex(selectedResourceTitleText != null ? selectedResourceTitleText.transform : null, 0);
            SetSiblingIndex(selectedResourceDetailText != null ? selectedResourceDetailText.transform : null, 1);

            Transform previewTransform = previewRawImage != null
                ? previewRawImage.transform
                : previewImage != null
                    ? previewImage.transform
                    : null;
            SetSiblingIndex(previewTransform, 2);
            SetSiblingIndex(previewStatusText != null ? previewStatusText.transform : null, 3);
            SetSiblingIndex(referenceSummaryText != null ? referenceSummaryText.transform : null, 4);
            SetSiblingIndex(resourceStatusText != null ? resourceStatusText.transform : null, 5);
            SetSiblingIndex(backButton != null ? backButton.transform.parent : null, 6);

            SetFixedBlockHeight(selectedResourceTitleText, 42f);
            SetFixedBlockHeight(selectedResourceDetailText, 96f);
            SetFlexibleBlock(previewRawImage != null ? (Component)previewRawImage : previewImage, 168f);
            SetFixedBlockHeight(previewStatusText, 28f);
            SetFixedBlockHeight(referenceSummaryText, 72f);
            SetFixedBlockHeight(resourceStatusText, 30f);

            RectTransform buttonsRoot = backButton != null ? backButton.transform.parent as RectTransform : null;
            SetFixedBlockHeight(buttonsRoot, 108f);
            if (buttonsRoot != null)
            {
                GridLayoutGroup buttonsLayout = buttonsRoot.GetComponent<GridLayoutGroup>();
                if (buttonsLayout != null)
                {
                    buttonsLayout.cellSize = new Vector2(168f, 44f);
                    buttonsLayout.spacing = new Vector2(10f, 10f);
                    buttonsLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                    buttonsLayout.constraintCount = 3;
                }
            }
        }

        private static LayoutElement EnsureLayoutElement(Component target)
        {
            if (target == null)
            {
                return null;
            }

            return target.GetComponent<LayoutElement>() ?? target.gameObject.AddComponent<LayoutElement>();
        }

        private static void SetFixedBlockHeight(Component target, float preferredHeight)
        {
            LayoutElement layoutElement = EnsureLayoutElement(target);
            if (layoutElement == null)
            {
                return;
            }

            layoutElement.minHeight = preferredHeight;
            layoutElement.preferredHeight = preferredHeight;
            layoutElement.flexibleHeight = 0f;
        }

        private static void SetFlexibleBlock(Component target, float minHeight)
        {
            LayoutElement layoutElement = EnsureLayoutElement(target);
            if (layoutElement == null)
            {
                return;
            }

            layoutElement.minHeight = minHeight;
            layoutElement.preferredHeight = -1f;
            layoutElement.flexibleHeight = 1f;
        }

        private static void SetSiblingIndex(Transform target, int siblingIndex)
        {
            if (target == null)
            {
                return;
            }

            target.SetSiblingIndex(siblingIndex);
        }

        /// <summary>
        /// 用途：在离开资源库前缓存当前搜索词、筛选标签、选中资源和滚动位置，保证再次进入时能回到上一次浏览上下文。
        /// 约束：仅缓存运行时界面状态，不把这些信息写入项目配置文件。
        /// 影响：创作者从资源库返回场景管理后，再次打开资源库时不需要重新定位到刚才的资源。
        /// </summary>
        private void CaptureBrowseState()
        {
            cachedSearchKeyword = searchInputField != null ? searchInputField.text?.Trim() ?? string.Empty : string.Empty;
            cachedTypeFilter = activeTypeFilter;
            cachedSelectedResourcePath = selectedEntry?.storedPath ?? string.Empty;
            cachedResourceListScrollPosition = resourceListScrollRect != null
                ? resourceListScrollRect.verticalNormalizedPosition
                : 1f;
        }

        /// <summary>
        /// 用途：在资源库重新打开前把上一次缓存的浏览状态回填到 UI 控件上。
        /// 约束：这里只回填搜索词和筛选标签，资源列表与选中项仍由后续刷新流程决定。
        /// 影响：资源库再次打开时会沿用上次的筛选条件，而不是每次都从“全部资源”重新开始。
        /// </summary>
        private void ApplyCachedBrowseState()
        {
            if (searchInputField != null)
            {
                searchInputField.SetTextWithoutNotify(cachedSearchKeyword);
            }

            activeTypeFilter = cachedTypeFilter;
        }

        /// <summary>
        /// 用途：在资源列表刷新完成后恢复滚动位置，尽量回到创作者上一次浏览的位置。
        /// 约束：如果当前列表为空，则直接回到顶部，避免保留无意义的旧滚动值。
        /// 影响：频繁在场景管理和资源库之间切换时，资源列表不会总是跳回起点。
        /// </summary>
        private void RestoreBrowseStateAfterRefresh()
        {
            if (resourceListScrollRect == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();
            resourceListScrollRect.verticalNormalizedPosition = filteredResources.Count > 0
                ? Mathf.Clamp01(cachedResourceListScrollPosition)
                : 1f;
        }

        /// <summary>
        /// 用途：在项目切换时重置资源库的临时浏览状态，避免旧项目的筛选结果污染新项目。
        /// 约束：这里只清空运行时缓存，不重置工作区标题和说明文本。
        /// 影响：资源库跨项目切换时会回到“全部资源 + 顶部滚动 + 未选择”的稳定初始状态。
        /// </summary>
        private void ResetBrowseState(string projectRootPath)
        {
            cachedProjectRootPath = NormalizeProjectRootPath(projectRootPath);
            cachedSearchKeyword = string.Empty;
            cachedSelectedResourcePath = string.Empty;
            cachedResourceListScrollPosition = 1f;
            cachedTypeFilter = ResourceTypeFilter.All;
            activeTypeFilter = ResourceTypeFilter.All;
            selectedEntry = null;
        }

        /// <summary>
        /// 用途：统一规范项目根目录字符串，便于资源库在项目切换时做大小写无关比较。
        /// 约束：空路径直接返回空串，避免后续比较逻辑混入 `null`。
        /// 影响：Windows 环境下项目路径大小写变化不会误判为一次新的项目切换。
        /// </summary>
        private static string NormalizeProjectRootPath(string projectRootPath)
        {
            return string.IsNullOrWhiteSpace(projectRootPath)
                ? string.Empty
                : PathManager.NormalizePath(projectRootPath);
        }

        private void CacheWorkspaceTexts()
        {
            if (workspaceTitleText != null && string.IsNullOrWhiteSpace(cachedWorkspaceTitle))
            {
                cachedWorkspaceTitle = workspaceTitleText.text;
            }

            if (workspaceInfoText != null && string.IsNullOrWhiteSpace(cachedWorkspaceInfo))
            {
                cachedWorkspaceInfo = workspaceInfoText.text;
            }
        }

        private void EnsureOpenResourceLibraryButton()
        {
            RectTransform buttonsRoot = ResourceUiUtility.TryRequireChild<RectTransform>(transform, "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot");
            if (buttonsRoot == null)
            {
                return;
            }

            openResourceLibraryButton = ResourceUiUtility.TryRequireChild<Button>(transform, "WorkspaceRoot/SceneManagementRoot/SceneDetailSection/SceneActionButtonsRoot/OpenResourceLibraryButton");
            if (openResourceLibraryButton == null)
            {
                Button template = buttonsRoot.GetComponentInChildren<Button>(true);
                if (template == null)
                {
                    return;
                }

                openResourceLibraryButton = Instantiate(template, buttonsRoot);
                openResourceLibraryButton.gameObject.name = "OpenResourceLibraryButton";
                openResourceLibraryButton.gameObject.SetActive(true);
            }

            ResourceUiUtility.SetButtonLabel(openResourceLibraryButton, "资源库");
            openResourceLibraryButton.onClick.RemoveAllListeners();
            openResourceLibraryButton.onClick.AddListener(Show);
            SynchronizeOpenButtonState(!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath));
        }

        private void BuildTypeTabs()
        {
            CreateTypeTab(ResourceTypeFilter.All, "全部");
            CreateTypeTab(ResourceTypeFilter.Image, "图片");
            CreateTypeTab(ResourceTypeFilter.Audio, "音频");
            CreateTypeTab(ResourceTypeFilter.Other, "其他");
            UpdateTabStates();
        }

        private void CreateTypeTab(ResourceTypeFilter filter, string label)
        {
            Button tabButton = Instantiate(typeTabTemplate, typeTabsRoot);
            tabButton.gameObject.name = filter + "TypeTabButton";
            tabButton.gameObject.SetActive(true);
            ResourceUiUtility.SetButtonLabel(tabButton, label);
            tabButton.onClick.RemoveAllListeners();
            tabButton.onClick.AddListener(() =>
            {
                activeTypeFilter = filter;
                UpdateTabStates();
                ApplyFilters(true);
            });
            resourceTabViews.Add(new ResourceTabView { Button = tabButton, Filter = filter });
        }

        private void RefreshResources(string preferredSelectionPath)
        {
            StopAudioPreview();
            allResources.Clear();
            filteredResources.Clear();
            referenceInfos.Clear();

            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                ShowStatus("当前未打开项目，无法加载资源。", true);
                return;
            }

            allResources.AddRange(resourceScanner.ScanProjectAssets(projectRootPath));
            foreach (KeyValuePair<string, ResourceReferenceInfo> pair in referenceScanner.ScanProjectReferences(projectRootPath))
            {
                referenceInfos[pair.Key] = pair.Value;
            }

            ApplyFilters(true, preferredSelectionPath);
            ShowStatus($"已加载 {allResources.Count} 项资源。");
        }

        private void ApplyFilters(bool keepSelection, string preferredSelectionPath = null)
        {
            filteredResources.Clear();
            string keyword = searchInputField.text?.Trim() ?? string.Empty;
            for (int i = 0; i < allResources.Count; i++)
            {
                ResourceEntry entry = allResources[i];
                if (!MatchesTypeFilter(entry) || !ResourceUiUtility.MatchesKeyword(entry, keyword))
                {
                    continue;
                }

                filteredResources.Add(entry);
            }

            RebuildResourceList();

            string selectionPath = !string.IsNullOrWhiteSpace(preferredSelectionPath)
                ? preferredSelectionPath
                : (keepSelection ? selectedEntry?.storedPath ?? cachedSelectedResourcePath : string.Empty);
            ResourceEntry nextSelection = null;
            if (keepSelection && !string.IsNullOrWhiteSpace(selectionPath))
            {
                nextSelection = filteredResources.Find(entry => string.Equals(entry.storedPath, selectionPath, StringComparison.OrdinalIgnoreCase));
            }

            if (nextSelection == null && filteredResources.Count > 0)
            {
                nextSelection = filteredResources[0];
            }

            selectedEntry = nextSelection;
            cachedSelectedResourcePath = selectedEntry?.storedPath ?? string.Empty;
            UpdateDetailState();
            UpdateResourceItemStyles();
            UpdateActionButtons();
        }

        private void RebuildResourceList()
        {
            for (int i = resourceItemViews.Count - 1; i >= 0; i--)
            {
                resourceItemViews[i]?.ReleaseVisual();
                if (resourceItemViews[i]?.Button != null)
                {
                    Destroy(resourceItemViews[i].Button.gameObject);
                }
            }

            resourceItemViews.Clear();

            for (int i = 0; i < filteredResources.Count; i++)
            {
                ResourceEntry entry = filteredResources[i];
                Button itemButton = Instantiate(resourceItemTemplate, listContent);
                itemButton.gameObject.name = ResourceUiUtility.SanitizeName(entry.fileName) + "ResourceItem";
                itemButton.gameObject.SetActive(true);
                itemButton.onClick.RemoveAllListeners();
                itemButton.onClick.AddListener(() => SelectResource(entry));

                Text label = itemButton.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = $"{entry.fileName}\n{ResourceUiUtility.GetTypeLabel(entry.resourceType)} | 引用 {ResourceUiUtility.GetReferenceCount(referenceInfos, entry.storedPath)}";
                    label.fontSize = 14;
                }

                Image background = itemButton.GetComponent<Image>();
                ResourceItemView itemView = new ResourceItemView { Button = itemButton, Entry = entry, Background = background };
                resourceItemViews.Add(itemView);
                ApplyItemThumbnail(itemView);
            }
        }

        private void ApplyItemThumbnail(ResourceItemView itemView)
        {
            if (itemView?.Background == null || itemView.Entry == null)
            {
                return;
            }

            if (itemView.Entry.resourceType != ResourceType.Image)
            {
                itemView.Background.color = ResourceUiUtility.GetFallbackItemColor(itemView.Entry.resourceType);
                return;
            }

            if (!SpritePreviewer.TryLoadThumbnailFromStoredPath(itemView.Entry.storedPath, ProjectLoader.CurrentProjectRootPath, 256, out Texture2D thumbnail, out _))
            {
                itemView.Background.color = ResourceUiUtility.GetFallbackItemColor(itemView.Entry.resourceType);
                return;
            }

            itemView.LoadedTexture = thumbnail;
            itemView.LoadedSprite = Sprite.Create(thumbnail, new Rect(0f, 0f, thumbnail.width, thumbnail.height), new Vector2(0.5f, 0.5f));
            itemView.Background.sprite = itemView.LoadedSprite;
            itemView.Background.preserveAspect = true;
            itemView.Background.color = Color.white;
        }

        private void SelectResource(ResourceEntry entry)
        {
            selectedEntry = entry;
            cachedSelectedResourcePath = selectedEntry?.storedPath ?? string.Empty;
            StopAudioPreview();
            UpdateDetailState();
            UpdateResourceItemStyles();
            UpdateActionButtons();
        }

        private void UpdateDetailState()
        {
            if (selectedEntry == null)
            {
                selectedResourceTitleText.text = "未选择资源";
                selectedResourceDetailText.text = "请先从列表中选择一个资源。";
                referenceSummaryText.text = "引用统计：0";
                spritePreviewer.ClearPreview("暂无预览");
                UpdateActionButtons();
                return;
            }

            selectedResourceTitleText.text = selectedEntry.fileName;
            selectedResourceDetailText.text = $"路径：{selectedEntry.storedPath}\n类型：{ResourceUiUtility.GetTypeLabel(selectedEntry.resourceType)}\n大小：{ResourceUiUtility.FormatFileSize(selectedEntry.fileSizeBytes)}\n修改时间：{selectedEntry.lastWriteTimeUtc}";
            referenceSummaryText.text = ResourceUiUtility.BuildReferenceSummary(referenceInfos.TryGetValue(selectedEntry.storedPath ?? string.Empty, out ResourceReferenceInfo info) ? info : null);
            RefreshPreviewState(selectedEntry);
            UpdateActionButtons();
        }

        private void HandleImportClicked()
        {
            if (!resourceImporter.TryImportResource(ProjectLoader.CurrentProjectRootPath, out ResourceEntry importedEntry, out string errorMessage, "选择要导入的资源"))
            {
                if (!string.IsNullOrWhiteSpace(errorMessage))
                {
                    ShowStatus(errorMessage, true);
                }
                return;
            }

            RefreshResources(importedEntry != null ? importedEntry.storedPath : string.Empty);
            ShowStatus(importedEntry != null ? $"已导入资源：{importedEntry.fileName}" : "资源导入完成。");
        }

        private void HandleDeleteClicked()
        {
            if (selectedEntry == null)
            {
                ShowStatus("请先选择要删除的资源。", true);
                return;
            }

            referenceInfos.TryGetValue(selectedEntry.storedPath ?? string.Empty, out ResourceReferenceInfo referenceInfo);
            if (!resourceDeletionService.TryDeleteResource(ProjectLoader.CurrentProjectRootPath, selectedEntry, referenceInfo, out string warningMessage, out string errorMessage))
            {
                ShowStatus(errorMessage, true);
                return;
            }

            string deletedFileName = selectedEntry.fileName;
            selectedEntry = null;
            RefreshResources(string.Empty);
            ShowStatus(string.IsNullOrWhiteSpace(warningMessage) ? $"已删除资源：{deletedFileName}" : $"{warningMessage} 已删除：{deletedFileName}", !string.IsNullOrWhiteSpace(warningMessage));
        }

        private void HandlePreviewClicked()
        {
            if (selectedEntry == null)
            {
                ShowStatus("请先选择资源。", true);
                return;
            }

            if (selectedEntry.resourceType == ResourceType.Audio)
            {
                if (IsPreviewingSelectedAudio())
                {
                    StopAudioPreview();
                    RefreshPreviewState(selectedEntry);
                    UpdateActionButtons();
                    ShowStatus($"已停止播放：{selectedEntry.fileName}");
                    return;
                }

                StartAudioPreview(selectedEntry);
                return;
            }

            RefreshPreviewState(selectedEntry);
            UpdateActionButtons();
            ShowStatus(IsTextPreviewSupported(selectedEntry.extension) ? "文本预览已刷新。" : "预览区已更新。");
        }

        private void StartAudioPreview(ResourceEntry entry)
        {
            StopAudioPreview();
            if (entry == null)
            {
                ShowStatus("未找到可预览的音频资源。", true);
                return;
            }

            previewAudioCoroutine = StartCoroutine(PlayAudioPreview(entry));
            UpdateActionButtons();
        }

        private IEnumerator PlayAudioPreview(ResourceEntry entry)
        {
            string absolutePath = SpritePreviewer.ResolveStoredAssetAbsolutePath(entry.storedPath, ProjectLoader.CurrentProjectRootPath);
            if (!FileManager.Exists(absolutePath))
            {
                previewAudioCoroutine = null;
                ShowStatus("音频文件不存在，无法预览。", true);
                yield break;
            }

            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip($"file:///{absolutePath.Replace("\\", "/")}", AudioType.UNKNOWN))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    previewAudioCoroutine = null;
                    ShowStatus($"音频预览失败：{request.error}", true);
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    previewAudioCoroutine = null;
                    ShowStatus("音频解码失败，无法预览。", true);
                    yield break;
                }

                previewAudioSource.clip = clip;
                previewAudioSource.loop = false;
                previewAudioSource.Play();
                previewingAudioStoredPath = entry.storedPath ?? string.Empty;
                previewAudioCoroutine = null;
                RefreshPreviewState(entry);
                UpdateActionButtons();
                ShowStatus($"正在播放：{entry.fileName}");
            }
        }

        private void StopAudioPreview()
        {
            if (previewAudioCoroutine != null)
            {
                StopCoroutine(previewAudioCoroutine);
                previewAudioCoroutine = null;
            }

            if (previewAudioSource == null)
            {
                return;
            }

            if (previewAudioSource.isPlaying)
            {
                previewAudioSource.Stop();
            }

            if (previewAudioSource.clip != null)
            {
                Destroy(previewAudioSource.clip);
                previewAudioSource.clip = null;
            }

            previewingAudioStoredPath = string.Empty;
        }

        private void UpdateActionButtons()
        {
            bool hasSelection = selectedEntry != null;
            previewButton.interactable = hasSelection;
            deleteButton.interactable = hasSelection;
            if (!hasSelection)
            {
                ResourceUiUtility.SetButtonLabel(previewButton, "预览/播放");
                return;
            }

            if (selectedEntry.resourceType == ResourceType.Audio)
            {
                ResourceUiUtility.SetButtonLabel(previewButton, IsPreviewingSelectedAudio() ? "停止播放" : "预览/播放");
                return;
            }

            ResourceUiUtility.SetButtonLabel(previewButton, "刷新预览");
        }

        /// <summary>
        /// 用途：根据当前资源类型刷新右侧预览区，统一承接图片、音频和文本类资源的详情展示。
        /// 约束：这里只更新详情区内容，不触发列表刷新或重新扫描资源目录。
        /// 影响：资源库现在可以对文本类资源给出内容摘要，对音频资源给出播放状态提示。
        /// </summary>
        private void RefreshPreviewState(ResourceEntry entry)
        {
            if (entry == null)
            {
                spritePreviewer.ClearPreview("暂无预览");
                return;
            }

            if (entry.resourceType == ResourceType.Image)
            {
                RefreshImagePreview(entry);
                return;
            }

            if (entry.resourceType == ResourceType.Audio)
            {
                RefreshAudioPreviewState(entry);
                return;
            }

            if (TryBuildTextPreview(entry, out string textPreview))
            {
                spritePreviewer.ClearPreview(textPreview);
                return;
            }

            spritePreviewer.ClearPreview("当前资源类型暂无直接预览。\n请结合路径和引用摘要确认资源用途。");
        }

        /// <summary>
        /// 用途：刷新图片资源缩略图，并在加载失败时把错误直接展示到预览区。
        /// </summary>
        private void RefreshImagePreview(ResourceEntry entry)
        {
            if (!spritePreviewer.TryPreviewStoredPath(entry.storedPath, ProjectLoader.CurrentProjectRootPath, out string errorMessage))
            {
                spritePreviewer.ClearPreview(string.IsNullOrWhiteSpace(errorMessage) ? "图片预览加载失败。" : errorMessage);
            }
        }

        /// <summary>
        /// 用途：为音频资源显示当前播放状态，避免右侧预览区长期停留在无信息状态。
        /// </summary>
        private void RefreshAudioPreviewState(ResourceEntry entry)
        {
            if (IsPreviewingSelectedAudio())
            {
                spritePreviewer.ClearPreview($"正在播放音频：{entry.fileName}\n点击“停止播放”可结束预览。");
                return;
            }

            spritePreviewer.ClearPreview("当前为音频资源。\n点击“预览/播放”可试听当前片段。");
        }

        /// <summary>
        /// 用途：从文本类资源里截取一段可读摘要，方便创作者快速确认脚本、说明或配置文件内容。
        /// 约束：只对预设扩展名开放文本预览，且摘要长度固定受限，避免大文件卡顿或挤压布局。
        /// </summary>
        private bool TryBuildTextPreview(ResourceEntry entry, out string previewText)
        {
            previewText = string.Empty;
            if (entry == null || !IsTextPreviewSupported(entry.extension))
            {
                return false;
            }

            string absolutePath = SpritePreviewer.ResolveStoredAssetAbsolutePath(entry.storedPath, ProjectLoader.CurrentProjectRootPath);
            if (!FileManager.TryReadAllText(absolutePath, out string fileContent))
            {
                previewText = "文本内容读取失败，无法生成预览。";
                return true;
            }

            string normalizedContent = (fileContent ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Trim();
            if (string.IsNullOrWhiteSpace(normalizedContent))
            {
                previewText = "文本预览：文件内容为空。";
                return true;
            }

            string snippet = normalizedContent.Length > TextPreviewCharacterLimit
                ? $"{normalizedContent.Substring(0, TextPreviewCharacterLimit)}…"
                : normalizedContent;
            previewText = $"文本预览：\n{snippet}";
            return true;
        }

        /// <summary>
        /// 用途：判断当前资源是否处于播放中的音频预览状态，供按钮文案和详情提示复用。
        /// </summary>
        private bool IsPreviewingSelectedAudio()
        {
            return selectedEntry != null
                   && previewAudioSource != null
                   && previewAudioSource.isPlaying
                   && string.Equals(previewingAudioStoredPath, selectedEntry.storedPath, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 用途：只为常见文本文件开放内容预览，避免把二进制“其他资源”误按文本方式读出乱码。
        /// </summary>
        private bool IsTextPreviewSupported(string extension)
        {
            return textPreviewExtensions.Contains(extension ?? string.Empty);
        }

        /// <summary>
        /// 用途：在音频自然播放结束后自动恢复预览区和按钮文案，避免界面一直停留在“停止播放”状态。
        /// </summary>
        private void TryHandleCompletedAudioPreview()
        {
            if (string.IsNullOrWhiteSpace(previewingAudioStoredPath)
                || previewAudioSource == null
                || previewAudioSource.isPlaying
                || previewAudioCoroutine != null)
            {
                return;
            }

            previewingAudioStoredPath = string.Empty;
            if (previewAudioSource.clip != null)
            {
                Destroy(previewAudioSource.clip);
                previewAudioSource.clip = null;
            }

            if (selectedEntry != null)
            {
                RefreshPreviewState(selectedEntry);
            }

            UpdateActionButtons();
        }

        private void UpdateResourceItemStyles()
        {
            for (int i = 0; i < resourceItemViews.Count; i++)
            {
                ResourceItemView itemView = resourceItemViews[i];
                if (itemView?.Background == null || itemView.Entry == null)
                {
                    continue;
                }

                bool isSelected = selectedEntry != null && string.Equals(itemView.Entry.storedPath, selectedEntry.storedPath, StringComparison.OrdinalIgnoreCase);
                if (itemView.LoadedSprite == null)
                {
                    itemView.Background.color = isSelected ? new Color(0.31f, 0.55f, 0.78f, 1f) : ResourceUiUtility.GetFallbackItemColor(itemView.Entry.resourceType);
                }
                else
                {
                    itemView.Background.color = isSelected ? new Color(0.85f, 0.92f, 1f, 1f) : Color.white;
                }
            }
        }

        private void UpdateTabStates()
        {
            for (int i = 0; i < resourceTabViews.Count; i++)
            {
                bool isSelected = resourceTabViews[i].Filter == activeTypeFilter;
                resourceTabViews[i].Button.interactable = !isSelected;
                Image image = resourceTabViews[i].Button.GetComponent<Image>();
                if (image != null)
                {
                    image.color = isSelected ? new Color(0.24f, 0.48f, 0.72f, 1f) : new Color(0.18f, 0.21f, 0.28f, 1f);
                }
            }
        }

        /// <summary>
        /// 用途：在面板销毁或列表重建前统一释放资源项缩略图，避免运行时创建的贴图和精灵对象残留。
        /// 约束：这里只处理资源库内部动态生成的视觉对象，不触碰场景内固定模板引用。
        /// 影响：修复资源库脚本销毁阶段的编译缺口，同时降低图片缩略图的内存残留风险。
        /// </summary>
        private void ClearResourceItemVisuals()
        {
            for (int i = 0; i < resourceItemViews.Count; i++)
            {
                resourceItemViews[i]?.ReleaseVisual();
            }
        }

        private bool MatchesTypeFilter(ResourceEntry entry)
        {
            if (entry == null)
            {
                return false;
            }

            switch (activeTypeFilter)
            {
                case ResourceTypeFilter.Image:
                    return entry.resourceType == ResourceType.Image;
                case ResourceTypeFilter.Audio:
                    return entry.resourceType == ResourceType.Audio;
                case ResourceTypeFilter.Other:
                    return entry.resourceType == ResourceType.Other;
                default:
                    return true;
            }
        }

        private static bool MatchesKeyword(ResourceEntry entry, string keyword)
        {
            if (entry == null)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(keyword))
            {
                return true;
            }

            return entry.fileName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0 || entry.storedPath.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private int GetReferenceCount(string storedPath)
        {
            return referenceInfos.TryGetValue(storedPath ?? string.Empty, out ResourceReferenceInfo referenceInfo) ? referenceInfo.totalReferenceCount : 0;
        }

        private string BuildReferenceSummary(string storedPath)
        {
            if (!referenceInfos.TryGetValue(storedPath ?? string.Empty, out ResourceReferenceInfo referenceInfo) || referenceInfo == null || referenceInfo.totalReferenceCount <= 0)
            {
                return "引用统计：0";
            }

            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            builder.Append("引用统计：").Append(referenceInfo.totalReferenceCount);
            int previewCount = Mathf.Min(3, referenceInfo.referenceItems.Count);
            for (int i = 0; i < previewCount; i++)
            {
                ResourceReferenceItem item = referenceInfo.referenceItems[i];
                builder.Append("\n").Append(item.sourceType).Append(" / ").Append(string.IsNullOrWhiteSpace(item.sourceName) ? item.sourceId : item.sourceName).Append(" / ").Append(item.fieldName);
            }

            if (referenceInfo.referenceItems.Count > previewCount)
            {
                builder.Append("\n……");
            }

            return builder.ToString();
        }

        private void ShowStatus(string message, bool isError = false)
        {
            if (resourceStatusText == null)
            {
                return;
            }

            resourceStatusText.text = message ?? string.Empty;
            resourceStatusText.color = isError ? new Color(1f, 0.52f, 0.52f, 1f) : new Color(0.82f, 0.89f, 0.98f, 1f);
        }

        private static string GetTypeLabel(ResourceType resourceType)
        {
            switch (resourceType)
            {
                case ResourceType.Image:
                    return "图片";
                case ResourceType.Audio:
                    return "音频";
                default:
                    return "其他";
            }
        }

        private static string FormatFileSize(long fileSizeBytes)
        {
            if (fileSizeBytes < 1024)
            {
                return $"{fileSizeBytes} B";
            }

            if (fileSizeBytes < 1024 * 1024)
            {
                return $"{fileSizeBytes / 1024f:0.0} KB";
            }

            return $"{fileSizeBytes / (1024f * 1024f):0.0} MB";
        }

        private static Color GetFallbackItemColor(ResourceType resourceType)
        {
            switch (resourceType)
            {
                case ResourceType.Image:
                    return new Color(0.28f, 0.42f, 0.62f, 1f);
                case ResourceType.Audio:
                    return new Color(0.27f, 0.58f, 0.47f, 1f);
                default:
                    return new Color(0.45f, 0.36f, 0.5f, 1f);
            }
        }

        private static string SanitizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Resource";
            }

            System.Text.StringBuilder builder = new System.Text.StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char current = value[i];
                builder.Append(char.IsLetterOrDigit(current) ? current : '_');
            }

            return builder.ToString();
        }

        private static void SetButtonLabel(Button button, string label)
        {
            if (button == null)
            {
                return;
            }

            Text text = button.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.text = label ?? string.Empty;
                text.fontSize = 15;
            }
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"未找到资源库节点：{path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"资源库节点缺少组件 {typeof(T).Name}：{path}");
            }

            return component;
        }

        private T TryRequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            return target != null ? target.GetComponent<T>() : null;
        }

        /// <summary>
        /// 用途：兼容资源库模板节点在不同阶段遗留的命名差异，优先复用现有固定节点而不是强制改场景结构。
        /// 约束：候选路径按稳定性从高到低排列，第一个命中的节点即作为最终引用。
        /// 影响：修复资源库主界面因模板仍叫 SceneListItemTemplate 而无法初始化的问题。
        /// </summary>
        private T RequireChildFromCandidates<T>(params string[] candidatePaths) where T : Component
        {
            T component = TryRequireChildFromCandidates<T>(candidatePaths);
            if (component != null)
            {
                return component;
            }

            throw new InvalidOperationException($"未找到资源库候选节点组件 {typeof(T).Name}。");
        }

        /// <summary>
        /// 用途：按顺序尝试解析多个兼容节点路径，避免历史场景节点重命名后立即破坏运行时流程。
        /// 约束：只返回第一个找到的组件，不负责自动创建缺失节点。
        /// 影响：资源库主界面和资源选择弹层都可以共用同一套旧模板结构。
        /// </summary>
        private T TryRequireChildFromCandidates<T>(params string[] candidatePaths) where T : Component
        {
            if (candidatePaths == null)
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

        private enum ResourceTypeFilter
        {
            All,
            Image,
            Audio,
            Other
        }

        private sealed class ResourceItemView
        {
            public Button Button;
            public ResourceEntry Entry;
            public Image Background;
            public Texture2D LoadedTexture;
            public Sprite LoadedSprite;

            public void ReleaseVisual()
            {
                if (LoadedSprite != null)
                {
                    UnityEngine.Object.Destroy(LoadedSprite);
                    LoadedSprite = null;
                }

                if (LoadedTexture != null)
                {
                    UnityEngine.Object.Destroy(LoadedTexture);
                    LoadedTexture = null;
                }
            }
        }

        private sealed class ResourceTabView
        {
            public Button Button;
            public ResourceTypeFilter Filter;
        }
    }
}
