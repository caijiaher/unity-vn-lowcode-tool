using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Characters.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;

namespace VisualNovelTool.Runtime.ResourceManagement.UI
{
    /// <summary>
    /// 资源库选择弹层。
    /// 用途：为场景配置、角色配置和功能内联编辑提供统一的资源浏览、筛选、预览和确认回填入口。
    /// 约束：仅驱动场景内固定 UGUI 节点，不在运行时临时拼整套弹层结构。
    /// </summary>
    public sealed class ResourceBrowserOverlayPanel : MonoBehaviour
    {
        private RectTransform overlayRoot;
        private Text titleText;
        private InputField searchInputField;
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
        private Button confirmSelectButton;
        private Button cancelButton;
        private Button refreshButton;
        private Button previewButton;
        private Button deleteButton;

        // 用途：复用第一批资源服务，避免弹层自己维护第二套扫描和统计逻辑。
        private readonly ResourceScanner resourceScanner = new ResourceScanner();
        private readonly ResourceReferenceScanner referenceScanner = new ResourceReferenceScanner();
        private readonly SpritePreviewer spritePreviewer = new SpritePreviewer();
        private readonly Dictionary<string, ResourceReferenceInfo> referenceInfos =
            new Dictionary<string, ResourceReferenceInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ResourceEntry> allResources = new List<ResourceEntry>();
        private readonly List<ResourceEntry> filteredResources = new List<ResourceEntry>();
        private readonly List<ResourceItemView> resourceItemViews = new List<ResourceItemView>();
        private readonly List<ResourceTabView> resourceTabViews = new List<ResourceTabView>();

        private ResourceEntry selectedEntry;
        private ResourceType? lockedResourceType;
        private ResourceTypeFilter activeTypeFilter = ResourceTypeFilter.All;
        private Action<string> confirmedCallback;
        private AudioSource previewAudioSource;
        private Coroutine previewAudioCoroutine;
        private bool initialized;

        public void Initialize()
        {
            if (initialized)
            {
                return;
            }

            CacheUiReferences();
            RegisterEvents();
            BuildTypeTabs();
            PrepareUiState();
            initialized = true;
        }

        /// <summary>
        /// 用途：在主场景初始化阶段提前准备资源选择弹层，避免创作者第一次点击“资源库选择”时才临时补节点导致交互卡顿。
        /// 约束：这里只做幂等初始化，不主动刷新资源列表。
        /// 影响：场景配置、角色配置和功能内联编辑首次打开资源库时会更稳定。
        /// </summary>
        private void Start()
        {
            Initialize();
        }

        private void OnDestroy()
        {
            spritePreviewer.Release();
            StopAudioPreview();
            ClearResourceItemVisuals();
        }

        /// <summary>
        /// 用途：为资源选择弹层提供统一的退出快捷键，降低频繁选择素材时的操作成本。
        /// 约束：仅在弹层实际显示时响应 Esc，避免影响其他界面输入。
        /// 影响：创作者可以在任何资源选择流程里直接按 Esc 关闭弹层。
        /// </summary>
        private void Update()
        {
            if (overlayRoot == null || !overlayRoot.gameObject.activeInHierarchy)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Hide();
            }
        }

        /// <summary>
        /// 打开资源选择弹层。
        /// 用途：按调用方给定的资源类型约束和当前值刷新资源列表，确认后只回传 storedPath。
        /// </summary>
        public void Show(
            string dialogTitle,
            ResourceType? allowedResourceType,
            string currentStoredPath,
            Action<string> onConfirmed)
        {
            Initialize();
            if (string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath))
            {
                ShowStatus("请先打开项目，再选择资源。", true);
                return;
            }

            confirmedCallback = onConfirmed;
            lockedResourceType = allowedResourceType;
            activeTypeFilter = ToFilter(allowedResourceType);
            searchInputField.SetTextWithoutNotify(string.Empty);
            titleText.text = string.IsNullOrWhiteSpace(dialogTitle) ? "选择资源" : dialogTitle;
            ShowStatus(string.Empty);

            overlayRoot.gameObject.SetActive(true);
            overlayRoot.SetAsLastSibling();
            UpdateTabStates();
            RefreshResources(currentStoredPath);
        }

        public void Hide()
        {
            if (overlayRoot != null)
            {
                overlayRoot.gameObject.SetActive(false);
            }

            StopAudioPreview();
            confirmedCallback = null;
            lockedResourceType = null;
            selectedEntry = null;
        }

        private void CacheUiReferences()
        {
            EnsureOverlayHierarchy();
            overlayRoot = ResourceUiUtility.RequireChild<RectTransform>(transform, "ProjectModalLayer/ResourceBrowserOverlay", "资源选择弹层");
            titleText = ResourceUiUtility.RequireChild<Text>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceListSection/ResourceListTitleText", "资源选择弹层");
            searchInputField = ResourceUiUtility.RequireChild<InputField>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceListSection/ResourceSearchInputField", "资源选择弹层");
            typeTabsRoot = ResourceUiUtility.RequireChild<RectTransform>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceListSection/TypeTabsRoot", "资源选择弹层");
            typeTabTemplate = ResourceUiUtility.RequireChild<Button>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceListSection/TypeTabsRoot/TypeTabButtonTemplate", "资源选择弹层");
            listContent = ResourceUiUtility.RequireChild<RectTransform>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceListSection/ResourceListScrollView/Viewport/Content", "资源选择弹层");
            resourceItemTemplate = ResourceUiUtility.RequireChildFromCandidates<Button>(
                transform,
                "资源选择弹层",
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceListSection/ResourceListScrollView/Viewport/Content/ResourceItemTemplate",
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceListSection/ResourceListScrollView/Viewport/Content/SceneListItemTemplate");
            selectedResourceTitleText = ResourceUiUtility.RequireChild<Text>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/SelectedResourceTitleText", "资源选择弹层");
            selectedResourceDetailText = ResourceUiUtility.RequireChild<Text>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/SelectedResourceDetailText", "资源选择弹层");
            previewRawImage = ResourceUiUtility.TryRequireChild<RawImage>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/PreviewRawImage");
            previewImage = ResourceUiUtility.TryRequireChild<Image>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/PreviewImage");
            previewStatusText = ResourceUiUtility.TryRequireChild<Text>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/PreviewStatusText");
            referenceSummaryText = ResourceUiUtility.RequireChild<Text>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/ReferenceSummaryText", "资源选择弹层");
            resourceStatusText = ResourceUiUtility.RequireChild<Text>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/ResourceStatusText", "资源选择弹层");
            confirmSelectButton = ResourceUiUtility.RequireChild<Button>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/ResourceActionButtonsRoot/ImportResourceButton", "资源选择弹层");
            cancelButton = ResourceUiUtility.RequireChild<Button>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/ResourceActionButtonsRoot/BackToSceneButton", "资源选择弹层");
            refreshButton = ResourceUiUtility.RequireChild<Button>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/ResourceActionButtonsRoot/RefreshResourceButton", "资源选择弹层");
            previewButton = ResourceUiUtility.RequireChild<Button>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/ResourceActionButtonsRoot/PreviewActionButton", "资源选择弹层");
            deleteButton = ResourceUiUtility.TryRequireChild<Button>(transform, "ProjectModalLayer/ResourceBrowserOverlay/ResourceDetailSection/ResourceActionButtonsRoot/DeleteResourceButton");

            previewAudioSource = GetComponent<AudioSource>();
            if (previewAudioSource == null)
            {
                previewAudioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        /// <summary>
        /// 确保资源选择弹层节点存在。
        /// 用途：优先复用场景中已经固定存在的资源库模板，避免为选择弹层再维护第二套基础 UGUI 结构。
        /// 影响：仅在缺少 ResourceBrowserOverlay 时克隆一次模板节点，后续都复用已生成节点。
        /// </summary>
        private void EnsureOverlayHierarchy()
        {
            Transform existingOverlay = transform.Find("ProjectModalLayer/ResourceBrowserOverlay");
            if (existingOverlay != null)
            {
                return;
            }

            Transform templateRoot = transform.Find("WorkspaceRoot/ResourceManagementRoot");
            Transform modalLayer = transform.Find("ProjectModalLayer");
            if (templateRoot == null || modalLayer == null)
            {
                throw new InvalidOperationException("Resource browser overlay template is missing.");
            }

            RectTransform clonedRoot = Instantiate(templateRoot.gameObject, modalLayer).GetComponent<RectTransform>();
            clonedRoot.gameObject.name = "ResourceBrowserOverlay";
            clonedRoot.gameObject.SetActive(false);
            clonedRoot.SetAsLastSibling();

            // 用途：把从工作区克隆出来的资源库面板改造成模态弹层，避免沿用原工作区锚点导致弹层位置跑偏。
            clonedRoot.anchorMin = Vector2.zero;
            clonedRoot.anchorMax = Vector2.one;
            clonedRoot.pivot = new Vector2(0.5f, 0.5f);
            clonedRoot.anchoredPosition = Vector2.zero;
            clonedRoot.offsetMin = Vector2.zero;
            clonedRoot.offsetMax = Vector2.zero;
            clonedRoot.sizeDelta = Vector2.zero;

            LayoutElement layoutElement = clonedRoot.GetComponent<LayoutElement>();
            if (layoutElement != null)
            {
                layoutElement.ignoreLayout = true;
            }
        }

        private void RegisterEvents()
        {
            searchInputField.onValueChanged.RemoveAllListeners();
            searchInputField.onValueChanged.AddListener(_ => ApplyFilters(keepSelection: true));

            confirmSelectButton.onClick.RemoveAllListeners();
            confirmSelectButton.onClick.AddListener(HandleConfirmClicked);

            cancelButton.onClick.RemoveAllListeners();
            cancelButton.onClick.AddListener(Hide);

            refreshButton.onClick.RemoveAllListeners();
            refreshButton.onClick.AddListener(() => RefreshResources(selectedEntry != null ? selectedEntry.storedPath : string.Empty));

            previewButton.onClick.RemoveAllListeners();
            previewButton.onClick.AddListener(HandlePreviewClicked);
        }

        private void PrepareUiState()
        {
            LayoutElement layoutElement = overlayRoot.GetComponent<LayoutElement>();
            if (layoutElement != null)
            {
                layoutElement.ignoreLayout = true;
            }

            ApplyOverlayBackdrop();
            overlayRoot.gameObject.SetActive(false);
            typeTabTemplate.gameObject.SetActive(false);
            resourceItemTemplate.gameObject.SetActive(false);

            spritePreviewer.Initialize(previewRawImage, previewImage, previewStatusText, 512);
            ResourceUiUtility.SetButtonLabel(confirmSelectButton, "确认选择");
            ResourceUiUtility.SetButtonLabel(cancelButton, "取消");
            ResourceUiUtility.SetButtonLabel(refreshButton, "刷新");
            ResourceUiUtility.SetButtonLabel(previewButton, "预览/播放");
            if (deleteButton != null)
            {
                deleteButton.gameObject.SetActive(false);
            }
            UpdateDetailState();
            UpdateActionButtons();
        }

        private void BuildTypeTabs()
        {
            ClearTypeTabs();
            CreateTypeTab(ResourceTypeFilter.All, "全部");
            CreateTypeTab(ResourceTypeFilter.Image, "图片");
            CreateTypeTab(ResourceTypeFilter.Audio, "音频");
            CreateTypeTab(ResourceTypeFilter.Other, "其他");
            UpdateTabStates();
        }

        private void RefreshResources(string preferredSelectionPath)
        {
            StopAudioPreview();
            allResources.Clear();
            filteredResources.Clear();
            referenceInfos.Clear();

            allResources.AddRange(resourceScanner.ScanProjectAssets(ProjectLoader.CurrentProjectRootPath));
            Dictionary<string, ResourceReferenceInfo> scannedInfos =
                referenceScanner.ScanProjectReferences(ProjectLoader.CurrentProjectRootPath);
            foreach (KeyValuePair<string, ResourceReferenceInfo> pair in scannedInfos)
            {
                referenceInfos[pair.Key] = pair.Value;
            }

            ApplyFilters(keepSelection: true, preferredSelectionPath);
            if (allResources.Count <= 0)
            {
                ShowStatus("当前项目资源库为空，请先导入素材。");
                return;
            }

            ShowStatus($"已加载 {allResources.Count} 项资源。");
        }

        private void ApplyFilters(bool keepSelection, string preferredSelectionPath = null)
        {
            filteredResources.Clear();
            string keyword = searchInputField.text?.Trim() ?? string.Empty;

            for (int i = 0; i < allResources.Count; i++)
            {
                ResourceEntry entry = allResources[i];
                if (!MatchesType(entry) || !ResourceUiUtility.MatchesKeyword(entry, keyword))
                {
                    continue;
                }

                filteredResources.Add(entry);
            }

            RebuildResourceList();

            ResourceEntry nextSelection = null;
            if (keepSelection && !string.IsNullOrWhiteSpace(preferredSelectionPath))
            {
                nextSelection = filteredResources.Find(entry =>
                    string.Equals(entry.storedPath, preferredSelectionPath, StringComparison.OrdinalIgnoreCase));
            }
            else if (keepSelection && selectedEntry != null)
            {
                nextSelection = filteredResources.Find(entry =>
                    string.Equals(entry.storedPath, selectedEntry.storedPath, StringComparison.OrdinalIgnoreCase));
            }

            SelectResource(nextSelection ?? (filteredResources.Count > 0 ? filteredResources[0] : null));
            UpdateTabStates();

            if (allResources.Count > 0 && filteredResources.Count <= 0)
            {
                ShowStatus("没有匹配当前筛选条件的资源。");
            }
        }

        private void RebuildResourceList()
        {
            ClearResourceItemVisuals();
            for (int i = listContent.childCount - 1; i >= 0; i--)
            {
                Transform child = listContent.GetChild(i);
                if (child == resourceItemTemplate.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }

            resourceItemViews.Clear();
            for (int i = 0; i < filteredResources.Count; i++)
            {
                CreateResourceItem(filteredResources[i]);
            }
        }

        private void CreateResourceItem(ResourceEntry entry)
        {
            Button itemButton = Instantiate(resourceItemTemplate, listContent);
            itemButton.gameObject.name = $"ResourceItem_{ResourceUiUtility.SanitizeName(entry.fileName)}";
            itemButton.gameObject.SetActive(true);
            itemButton.transition = Selectable.Transition.None;
            itemButton.onClick.RemoveAllListeners();

            Text label = itemButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.alignment = TextAnchor.UpperLeft;
                label.fontSize = 13;
                label.text = $"{entry.fileName}\n{ResourceUiUtility.GetTypeLabel(entry.resourceType)} | 引用 {ResourceUiUtility.GetReferenceCount(referenceInfos, entry.storedPath)}";
                label.supportRichText = false;

                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(14f, 12f);
                labelRect.offsetMax = new Vector2(-14f, -12f);
            }

            ResourceItemView view = new ResourceItemView
            {
                Button = itemButton,
                Entry = entry,
                Label = label,
                Background = itemButton.GetComponent<Image>()
            };

            ApplyThumbnail(view);
            itemButton.onClick.AddListener(() => SelectResource(entry));
            resourceItemViews.Add(view);
        }

        private void ApplyThumbnail(ResourceItemView itemView)
        {
            if (itemView == null || itemView.Entry == null)
            {
                return;
            }

            if (itemView.Entry.resourceType == ResourceType.Image)
            {
                if (SpritePreviewer.TryLoadThumbnailFromStoredPath(
                        itemView.Entry.storedPath,
                        ProjectLoader.CurrentProjectRootPath,
                        128,
                        out Texture2D thumbnail,
                        out _))
                {
                    itemView.LoadedTexture = thumbnail;
                    itemView.LoadedSprite = Sprite.Create(
                        thumbnail,
                        new Rect(0f, 0f, thumbnail.width, thumbnail.height),
                        new Vector2(0.5f, 0.5f));
                    itemView.Background.sprite = itemView.LoadedSprite;
                    itemView.Background.preserveAspect = true;
                    itemView.Background.color = Color.white;
                    return;
                }
            }

            itemView.Background.color = ResourceUiUtility.GetFallbackItemColor(itemView.Entry.resourceType);
        }

        private void SelectResource(ResourceEntry entry)
        {
            selectedEntry = entry;
            StopAudioPreview();
            UpdateDetailState();
            UpdateItemStates();
            UpdateActionButtons();
        }

        private void UpdateDetailState()
        {
            if (selectedEntry == null)
            {
                selectedResourceTitleText.text = filteredResources.Count <= 0 ? "没有可选资源" : "未选择资源";
                selectedResourceDetailText.text = filteredResources.Count <= 0
                    ? "当前筛选结果为空，请调整关键字或分类。"
                    : "请先从列表中选择一个资源。";
                referenceSummaryText.text = "引用统计：0";
                spritePreviewer.ClearPreview("暂无预览");
                return;
            }

            selectedResourceTitleText.text = selectedEntry.fileName;
            selectedResourceDetailText.text =
                $"路径：{selectedEntry.storedPath}\n类型：{ResourceUiUtility.GetTypeLabel(selectedEntry.resourceType)}\n大小：{ResourceUiUtility.FormatFileSize(selectedEntry.fileSizeBytes)}\n修改时间：{selectedEntry.lastWriteTimeUtc:yyyy-MM-dd HH:mm:ss}";
            referenceSummaryText.text = ResourceUiUtility.BuildReferenceSummary(referenceInfos.TryGetValue(selectedEntry.storedPath ?? string.Empty, out ResourceReferenceInfo info) ? info : null);

            if (selectedEntry.resourceType == ResourceType.Image)
            {
                spritePreviewer.TryPreviewStoredPath(selectedEntry.storedPath, ProjectLoader.CurrentProjectRootPath, out _);
            }
            else
            {
                spritePreviewer.ClearPreview(selectedEntry.resourceType == ResourceType.Audio
                    ? "当前为音频资源，请点击“预览/播放”。"
                    : "当前资源类型暂无图像预览。");
            }
        }

        private void UpdateItemStates()
        {
            for (int i = 0; i < resourceItemViews.Count; i++)
            {
                ResourceItemView view = resourceItemViews[i];
                bool selected = selectedEntry != null &&
                                string.Equals(view.Entry.storedPath, selectedEntry.storedPath, StringComparison.OrdinalIgnoreCase);
                if (view.Background != null)
                {
                    if (view.LoadedSprite != null)
                    {
                        view.Background.color = selected
                            ? new Color(0.86f, 0.93f, 1f, 1f)
                            : Color.white;
                    }
                    else
                    {
                        view.Background.color = selected
                            ? new Color(0.22f, 0.47f, 0.72f, 0.98f)
                            : ResourceUiUtility.GetFallbackItemColor(view.Entry.resourceType);
                    }
                }
            }
        }

        private void UpdateActionButtons()
        {
            confirmSelectButton.interactable = selectedEntry != null;
            previewButton.interactable = selectedEntry != null;
            ResourceUiUtility.SetButtonLabel(previewButton, selectedEntry != null && selectedEntry.resourceType == ResourceType.Audio
                ? "预览/播放"
                : "刷新预览");
        }

        /// <summary>
        /// 用途：把资源库选择弹层改成高遮罩度的模态层，避免底下的场景配置界面透出来影响阅读。
        /// 约束：只调整弹层根节点和主内容区的背景，不改动资源列表或详情区的业务逻辑。
        /// 影响：资源库选择弹层打开后会更聚焦，也能稳定拦截下层点击。
        /// </summary>
        private void ApplyOverlayBackdrop()
        {
            if (overlayRoot == null)
            {
                return;
            }

            Image backdropImage = overlayRoot.GetComponent<Image>();
            if (backdropImage == null)
            {
                backdropImage = overlayRoot.gameObject.AddComponent<Image>();
            }

            backdropImage.color = new Color(0.07f, 0.09f, 0.12f, 0.96f);
            backdropImage.raycastTarget = true;

            CanvasGroup canvasGroup = overlayRoot.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = overlayRoot.gameObject.AddComponent<CanvasGroup>();
            }

            canvasGroup.alpha = 1f;
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;

            UpdatePanelBackground("ResourceListSection", new Color(0.15f, 0.18f, 0.22f, 0.98f));
            UpdatePanelBackground("ResourceDetailSection", new Color(0.16f, 0.19f, 0.24f, 0.98f));
        }

        /// <summary>
        /// 用途：统一提高弹层主内容区底色的不透明度，减少底层界面穿透造成的视觉干扰。
        /// 约束：找不到指定节点时静默跳过，避免因为样式节点差异导致弹层初始化失败。
        /// 影响：资源列表区和详情区会比工作区版本更适合作为模态弹层使用。
        /// </summary>
        private void UpdatePanelBackground(string relativePath, Color backgroundColor)
        {
            Transform targetTransform = overlayRoot.Find(relativePath);
            if (targetTransform == null)
            {
                return;
            }

            Image targetImage = targetTransform.GetComponent<Image>();
            if (targetImage == null)
            {
                return;
            }

            targetImage.color = backgroundColor;
        }

        private void HandleConfirmClicked()
        {
            if (selectedEntry == null)
            {
                ShowStatus("请先选择资源。", true);
                return;
            }

            confirmedCallback?.Invoke(selectedEntry.storedPath);
            Hide();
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
                StartAudioPreview(selectedEntry);
                return;
            }

            UpdateDetailState();
        }

        private void StartAudioPreview(ResourceEntry entry)
        {
            StopAudioPreview();
            previewAudioCoroutine = StartCoroutine(PlayAudio(entry));
        }

        private IEnumerator PlayAudio(ResourceEntry entry)
        {
            string absolutePath = SpritePreviewer.ResolveStoredAssetAbsolutePath(
                entry.storedPath,
                ProjectLoader.CurrentProjectRootPath);
            if (string.IsNullOrWhiteSpace(absolutePath) || !File.Exists(absolutePath))
            {
                ShowStatus("未找到音频文件。", true);
                yield break;
            }

            string requestUri = new Uri(absolutePath).AbsoluteUri;
            using (UnityWebRequest request =
                   UnityWebRequestMultimedia.GetAudioClip(requestUri, AudioType.UNKNOWN))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    ShowStatus($"音频预览失败：{request.error}", true);
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    ShowStatus("音频预览失败：未生成可播放片段。", true);
                    yield break;
                }

                previewAudioSource.clip = clip;
                previewAudioSource.Play();
                ShowStatus($"正在预览音频：{entry.fileName}");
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

            previewAudioSource.Stop();
            if (previewAudioSource.clip != null)
            {
                Destroy(previewAudioSource.clip);
                previewAudioSource.clip = null;
            }
        }

        private bool MatchesType(ResourceEntry entry)
        {
            if (entry == null)
            {
                return false;
            }

            if (lockedResourceType.HasValue)
            {
                return entry.resourceType == lockedResourceType.Value;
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

            return entry.fileName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
                   || entry.storedPath.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void CreateTypeTab(ResourceTypeFilter filter, string label)
        {
            Button button = Instantiate(typeTabTemplate, typeTabsRoot);
            button.gameObject.SetActive(true);
            button.gameObject.name = $"{filter}TabButton";
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() =>
            {
                activeTypeFilter = filter;
                ApplyFilters(keepSelection: true);
            });

            ResourceUiUtility.SetButtonLabel(button, label);
            resourceTabViews.Add(new ResourceTabView { Button = button, Filter = filter });
        }

        private void ClearTypeTabs()
        {
            for (int i = typeTabsRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = typeTabsRoot.GetChild(i);
                if (child == typeTabTemplate.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }

            resourceTabViews.Clear();
        }

        private void UpdateTabStates()
        {
            for (int i = 0; i < resourceTabViews.Count; i++)
            {
                ResourceTabView tab = resourceTabViews[i];
                bool selected = tab.Filter == activeTypeFilter;
                tab.Button.interactable = !selected;
                Image image = tab.Button.GetComponent<Image>();
                if (image != null)
                {
                    image.color = selected
                        ? new Color(0.24f, 0.48f, 0.72f, 1f)
                        : new Color(0.18f, 0.21f, 0.28f, 1f);
                }

                if (lockedResourceType.HasValue && tab.Filter != ToFilter(lockedResourceType))
                {
                    tab.Button.gameObject.SetActive(false);
                }
                else
                {
                    tab.Button.gameObject.SetActive(true);
                }
            }
        }

        private string BuildReferenceSummary(string storedPath)
        {
            if (!referenceInfos.TryGetValue(storedPath ?? string.Empty, out ResourceReferenceInfo info) || info == null)
            {
                return "引用统计：0";
            }

            if (info.totalReferenceCount <= 0)
            {
                return "引用统计：当前资源未被已知配置引用。";
            }

            string summary = $"引用统计：{info.totalReferenceCount}";
            int previewCount = Mathf.Min(info.referenceItems.Count, 3);
            for (int i = 0; i < previewCount; i++)
            {
                ResourceReferenceItem item = info.referenceItems[i];
                summary += $"\n- {item.sourceType} / {(string.IsNullOrWhiteSpace(item.sourceName) ? item.sourceId : item.sourceName)} / {item.fieldName}";
            }

            return summary;
        }

        private int GetReferenceCount(string storedPath)
        {
            return referenceInfos.TryGetValue(storedPath ?? string.Empty, out ResourceReferenceInfo info) && info != null
                ? info.totalReferenceCount
                : 0;
        }

        private void ShowStatus(string message, bool isError = false)
        {
            if (resourceStatusText != null)
            {
                resourceStatusText.text = message ?? string.Empty;
                resourceStatusText.color = isError
                    ? new Color(1f, 0.52f, 0.52f, 1f)
                    : new Color(0.82f, 0.89f, 0.98f, 1f);
            }
        }

        private void SetButtonLabel(Button button, string label)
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

        private void ClearResourceItemVisuals()
        {
            for (int i = 0; i < resourceItemViews.Count; i++)
            {
                ResourceItemView view = resourceItemViews[i];
                if (view == null)
                {
                    continue;
                }

                if (view.LoadedSprite != null)
                {
                    Destroy(view.LoadedSprite);
                    view.LoadedSprite = null;
                }

                if (view.LoadedTexture != null)
                {
                    Destroy(view.LoadedTexture);
                    view.LoadedTexture = null;
                }

                if (view.Background != null)
                {
                    view.Background.sprite = null;
                }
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

        private static string SanitizeName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return "Resource";
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            string sanitized = fileName;
            for (int i = 0; i < invalidChars.Length; i++)
            {
                sanitized = sanitized.Replace(invalidChars[i], '_');
            }

            return sanitized.Replace(' ', '_');
        }

        private static ResourceTypeFilter ToFilter(ResourceType? resourceType)
        {
            if (!resourceType.HasValue)
            {
                return ResourceTypeFilter.All;
            }

            switch (resourceType.Value)
            {
                case ResourceType.Image:
                    return ResourceTypeFilter.Image;
                case ResourceType.Audio:
                    return ResourceTypeFilter.Audio;
                default:
                    return ResourceTypeFilter.Other;
            }
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"未找到资源选择弹层节点：{path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"资源选择弹层节点缺少组件 {typeof(T).Name}：{path}");
            }

            return component;
        }

        private T TryRequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            return target != null ? target.GetComponent<T>() : null;
        }

        /// <summary>
        /// 用途：兼容资源选择弹层复用旧资源库模板时的节点命名差异，避免只因模板名未统一就导致弹层直接报错。
        /// 约束：调用方需按优先级传入候选路径；这里只负责返回第一个已存在的组件。
        /// 影响：修复“从资源库选择”时找不到 ResourceItemTemplate 的异常。
        /// </summary>
        private T RequireChildFromCandidates<T>(params string[] candidatePaths) where T : Component
        {
            T component = TryRequireChildFromCandidates<T>(candidatePaths);
            if (component != null)
            {
                return component;
            }

            throw new InvalidOperationException($"未找到资源选择弹层候选节点组件 {typeof(T).Name}。");
        }

        /// <summary>
        /// 用途：顺序尝试多个固定节点路径，兼容场景模板过渡期的命名差异。
        /// 约束：不会自动创建节点，只负责在已有层级中查找。
        /// 影响：资源选择弹层可以继续复用现有场景模板，不必立即重构整套 UGUI 节点。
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

        private static string GetResourceTypeLabel(ResourceType resourceType)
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

        private sealed class ResourceItemView
        {
            public Button Button;
            public ResourceEntry Entry;
            public Image Background;
            public Text Label;
            public Texture2D LoadedTexture;
            public Sprite LoadedSprite;
        }

        private sealed class ResourceTabView
        {
            public Button Button;
            public ResourceTypeFilter Filter;
        }
    }
}
