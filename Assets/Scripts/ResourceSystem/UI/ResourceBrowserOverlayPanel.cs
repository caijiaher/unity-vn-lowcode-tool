#if false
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
    /// 资源库选择弹层控制器。
    /// 用途：在场景配置、角色配置和功能内联编辑中复用统一的资源浏览、筛选、预览和确认选择流程。
    /// 约束：只驱动场景内固定 UGUI 节点，不在运行时临时拼整套弹层界面。
    /// </summary>
    public sealed class ResourceBrowserOverlayPanel : MonoBehaviour
    {
        // 弹层根节点固定挂在 ProjectModalLayer 下，打开时覆盖在现有配置面板之上。
        private RectTransform overlayRoot;
        private RectTransform dialogRoot;

        // 左侧浏览区负责搜索、类型切换和资源网格。
        private Text resourceListTitleText;
        private InputField resourceSearchInputField;
        private RectTransform typeTabsRoot;
        private Button typeTabButtonTemplate;
        private ScrollRect resourceListScrollRect;
        private RectTransform resourceListContent;
        private Button resourceItemTemplate;

        // 右侧详情区负责显示资源信息、预览和确认按钮。
        private Text selectedResourceTitleText;
        private Text selectedResourceDetailText;
        private RawImage previewRawImage;
        private Image previewImage;
        private Text previewStatusText;
        private Text referenceSummaryText;
        private Text resourceStatusText;
        private Button confirmSelectButton;
        private Button cancelButton;
        private Button refreshResourceButton;
        private Button previewActionButton;
        private Button deleteResourceButton;

        // 资源扫描、引用统计和图片预览复用第一批资源库已有能力，避免维护两套底层逻辑。
        private readonly ResourceScanner resourceScanner = new ResourceScanner();
        private readonly ResourceReferenceScanner referenceScanner = new ResourceReferenceScanner();
        private readonly SpritePreviewer detailPreviewer = new SpritePreviewer();
        private readonly Dictionary<string, ResourceReferenceInfo> referenceInfos =
            new Dictionary<string, ResourceReferenceInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ResourceEntry> allResources = new List<ResourceEntry>();
        private readonly List<ResourceEntry> filteredResources = new List<ResourceEntry>();
        private readonly List<ResourceItemView> resourceItemViews = new List<ResourceItemView>();
        private readonly List<ResourceTabView> resourceTabViews = new List<ResourceTabView>();

        private ResourceEntry selectedResourceEntry;
        private ResourceTypeFilter activeTypeFilter = ResourceTypeFilter.All;
        // 用途：当调用方明确只允许图片或音频时，锁定类型过滤，避免弹层中出现无关资源。
        private ResourceType? lockedResourceType;
        private Action<string> confirmSelectionCallback;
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
            RegisterButtonEvents();
            BuildTypeTabs();
            PrepareRuntimeUiState();
            initialized = true;
        }

        private void OnDestroy()
        {
            detailPreviewer.Release();
            ReleaseResourceItemVisuals();
            StopPreviewAudio();
        }

        /// <summary>
        /// 打开资源选择弹层。
        /// 用途：调用方传入当前资源路径和资源类型约束，弹层在当前项目资源库中完成选择后回写 storedPath。
        /// 影响：不会关闭底层配置面板，只是在其上方显示资源库浏览弹层。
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
                ShowStatus("璇峰厛鎵撳紑椤圭洰锛屽啀浣跨敤璧勬簮搴撻€夋嫨銆?", true);
                return;
            }

            confirmSelectionCallback = onConfirmed;
            lockedResourceType = allowedResourceType;
            activeTypeFilter = ConvertToTypeFilter(allowedResourceType);

            if (resourceSearchInputField != null)
            {
                resourceSearchInputField.SetTextWithoutNotify(string.Empty);
            }

            if (resourceListTitleText != null)
            {
                resourceListTitleText.text = string.IsNullOrWhiteSpace(dialogTitle) ? "璧勬簮搴撻€夋嫨" : dialogTitle;
            }

            overlayRoot.gameObject.SetActive(true);
            overlayRoot.SetAsLastSibling();
            UpdateTypeTabsVisibility();
            RefreshResourceBrowser(keepSelection: true, preferredSelectionPath: currentStoredPath);
            ShowStatus("璇蜂粠璧勬簮搴撻€夋嫨涓€涓凡瀵煎叆绱犳潗銆?");
        }

        public void Hide()
        {
            if (overlayRoot != null)
            {
                overlayRoot.gameObject.SetActive(false);
            }

            confirmSelectionCallback = null;
            lockedResourceType = null;
            selectedResourceEntry = null;
            StopPreviewAudio();
        }

        private void CacheUiReferences()
        {
            overlayRoot = RequireChild<RectTransform>("ProjectModalLayer/ResourceBrowserOverlay");
            dialogRoot = RequireChild<RectTransform>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog");
            resourceListTitleText =
                RequireChild<Text>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection/ResourceListTitleText");
            resourceSearchInputField =
                RequireChild<InputField>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection/ResourceSearchInputField");
            typeTabsRoot = FindPreferredChildWithComponent<RectTransform>(
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection",
                "TypeTabsRoot",
                child => child.GetComponent<HorizontalLayoutGroup>() != null);
            typeTabButtonTemplate = TryRequireChildFromCandidates<Button>(
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection/TypeTabsRoot/TypeTabButtonTemplate");
            resourceListScrollRect =
                RequireChild<ScrollRect>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection/ResourceListScrollView");
            resourceListContent =
                RequireChild<RectTransform>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection/ResourceListScrollView/Viewport/Content");
            resourceItemTemplate = TryRequireChildFromCandidates<Button>(
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection/ResourceListScrollView/Viewport/Content/ResourceItemTemplate",
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceListSection/ResourceListScrollView/Viewport/Content/SceneListItemTemplate");

            selectedResourceTitleText =
                RequireChild<Text>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/SelectedResourceTitleText");
            selectedResourceDetailText =
                RequireChild<Text>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/SelectedResourceDetailText");
            previewRawImage =
                TryRequireChild<RawImage>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/PreviewRawImage");
            previewImage =
                TryRequireChild<Image>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/PreviewImage");
            previewStatusText =
                TryRequireChild<Text>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/PreviewStatusText");
            referenceSummaryText =
                RequireChild<Text>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ReferenceSummaryText");
            resourceStatusText =
                RequireChild<Text>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceStatusText");

            confirmSelectButton = TryRequireChildFromCandidates<Button>(
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceActionButtonsRoot/ConfirmSelectButton",
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceActionButtonsRoot/ImportResourceButton");
            cancelButton = TryRequireChildFromCandidates<Button>(
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceActionButtonsRoot/CancelButton",
                "ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceActionButtonsRoot/BackToSceneButton");
            refreshResourceButton =
                RequireChild<Button>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceActionButtonsRoot/RefreshResourceButton");
            previewActionButton =
                RequireChild<Button>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceActionButtonsRoot/PreviewActionButton");
            deleteResourceButton =
                TryRequireChild<Button>("ProjectModalLayer/ResourceBrowserOverlay/ResourceBrowserDialog/ResourceDetailSection/ResourceActionButtonsRoot/DeleteResourceButton");

            previewAudioSource = GetComponent<AudioSource>();
            if (previewAudioSource == null)
            {
                previewAudioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        private void RegisterButtonEvents()
        {
            resourceSearchInputField.onValueChanged.RemoveAllListeners();
            resourceSearchInputField.onValueChanged.AddListener(_ => ApplyFiltersAndRefreshList(keepSelection: true));

            confirmSelectButton.onClick.RemoveAllListeners();
            confirmSelectButton.onClick.AddListener(HandleConfirmSelectClicked);

            cancelButton.onClick.RemoveAllListeners();
            cancelButton.onClick.AddListener(Hide);

            refreshResourceButton.onClick.RemoveAllListeners();
            refreshResourceButton.onClick.AddListener(() => RefreshResourceBrowser(keepSelection: true));

            previewActionButton.onClick.RemoveAllListeners();
            previewActionButton.onClick.AddListener(HandlePreviewActionClicked);
        }

        private void PrepareRuntimeUiState()
        {
            overlayRoot.gameObject.SetActive(false);
            resourceItemTemplate.gameObject.SetActive(false);
            typeTabButtonTemplate.gameObject.SetActive(false);

            if (deleteResourceButton != null)
            {
                deleteResourceButton.gameObject.SetActive(false);
            }

            detailPreviewer.Initialize(previewRawImage, previewImage, previewStatusText, 512);
            PrepareResourceGridLayout();
            PrepareStaticTexts();
            UpdateActionButtons();
            UpdateDetailState();
        }

        private void PrepareResourceGridLayout()
        {
            LayoutGroup existingLayoutGroup = resourceListContent.GetComponent<LayoutGroup>();
            if (existingLayoutGroup != null && !(existingLayoutGroup is GridLayoutGroup))
            {
                DestroyImmediate(existingLayoutGroup);
            }

            GridLayoutGroup gridLayoutGroup = resourceListContent.GetComponent<GridLayoutGroup>();
            if (gridLayoutGroup == null)
            {
                gridLayoutGroup = resourceListContent.gameObject.AddComponent<GridLayoutGroup>();
            }

            gridLayoutGroup.cellSize = new Vector2(150f, 120f);
            gridLayoutGroup.spacing = new Vector2(12f, 12f);
            gridLayoutGroup.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayoutGroup.constraintCount = 2;
            gridLayoutGroup.startAxis = GridLayoutGroup.Axis.Horizontal;
            gridLayoutGroup.startCorner = GridLayoutGroup.Corner.UpperLeft;
            gridLayoutGroup.childAlignment = TextAnchor.UpperLeft;
        }

        private void PrepareStaticTexts()
        {
            selectedResourceTitleText.text = "鏈€夋嫨璧勬簮";
            selectedResourceDetailText.text = "璇蜂粠宸︿晶璧勬簮缃戞牸涓€夋嫨涓€涓祫婧愩€?";
            referenceSummaryText.text = "寮曠敤缁熻锛氬綋鍓嶆湭閫夋嫨璧勬簮銆?";
            resourceStatusText.text = "璇峰厛鎵撳紑椤圭洰锛屽啀浠庤祫婧愬簱閫夋嫨绱犳潗銆?";

            SetButtonLabel(confirmSelectButton, "浣跨敤璧勬簮");
            SetButtonLabel(cancelButton, "鍙栨秷");
            SetButtonLabel(refreshResourceButton, "鍒锋柊璧勬簮");
            SetButtonLabel(previewActionButton, "闊抽棰勮");

            if (previewImage != null)
            {
                Text previewImageLabel = previewImage.GetComponentInChildren<Text>(true);
                if (previewImageLabel != null)
                {
                    previewImageLabel.text = string.Empty;
                }
            }
        }

        private void BuildTypeTabs()
        {
            ClearTypeTabs();
            CreateTypeTab(ResourceTypeFilter.All, "鍏ㄩ儴");
            CreateTypeTab(ResourceTypeFilter.Image, "鍥剧墖");
            CreateTypeTab(ResourceTypeFilter.Audio, "闊抽");
            CreateTypeTab(ResourceTypeFilter.Other, "鍏朵粬");
            UpdateTypeTabStyles();
        }

        private void RefreshResourceBrowser(bool keepSelection, string preferredSelectionPath = null)
        {
            string previousSelectionPath = keepSelection && selectedResourceEntry != null
                ? selectedResourceEntry.storedPath
                : preferredSelectionPath;
            string normalizedSelectionPath = NormalizeSelectionPath(previousSelectionPath);

            StopPreviewAudio();
            allResources.Clear();
            filteredResources.Clear();
            referenceInfos.Clear();

            allResources.AddRange(resourceScanner.ScanProjectAssets(ProjectLoader.CurrentProjectRootPath));
            Dictionary<string, ResourceReferenceInfo> scannedReferences =
                referenceScanner.ScanProjectReferences(ProjectLoader.CurrentProjectRootPath);
            foreach (KeyValuePair<string, ResourceReferenceInfo> pair in scannedReferences)
            {
                referenceInfos[pair.Key] = pair.Value;
            }

            ApplyFiltersAndRefreshList(keepSelection, normalizedSelectionPath);
        }

        private void ApplyFiltersAndRefreshList(bool keepSelection, string preferredSelectionPath = null)
        {
            filteredResources.Clear();
            string keyword = resourceSearchInputField != null
                ? resourceSearchInputField.text?.Trim() ?? string.Empty
                : string.Empty;

            for (int i = 0; i < allResources.Count; i++)
            {
                ResourceEntry entry = allResources[i];
                if (!MatchesTypeFilter(entry))
                {
                    continue;
                }

                if (!MatchesKeyword(entry, keyword))
                {
                    continue;
                }

                filteredResources.Add(entry);
            }

            RefreshResourceListVisuals();

            ResourceEntry nextSelection = null;
            if (keepSelection && !string.IsNullOrWhiteSpace(preferredSelectionPath))
            {
                nextSelection = filteredResources.Find(entry =>
                    string.Equals(entry.storedPath, preferredSelectionPath, StringComparison.OrdinalIgnoreCase));
            }

            SelectResource(nextSelection ?? (filteredResources.Count > 0 ? filteredResources[0] : null));
            UpdateTypeTabStyles();

            if (filteredResources.Count == 0)
            {
                ShowStatus(allResources.Count == 0
                    ? "褰撳墠椤圭洰璧勬簮搴撲负绌猴紝璇峰厛瀵煎叆绱犳潗銆?"
                    : "褰撳墠鎼滅储鍜岀被鍨嬫潯浠朵笅鏈壘鍒拌祫婧愩€?");
            }
        }

        private void RefreshResourceListVisuals()
        {
            ClearResourceListItems();
            resourceItemViews.Clear();

            for (int i = 0; i < filteredResources.Count; i++)
            {
                CreateResourceItem(filteredResources[i]);
            }
        }

        private void CreateResourceItem(ResourceEntry entry)
        {
            Button itemButton = Instantiate(resourceItemTemplate, resourceListContent);
            itemButton.gameObject.name = $"OverlayResourceItem_{SanitizeName(entry.fileName)}";
            itemButton.gameObject.SetActive(true);
            itemButton.transition = Selectable.Transition.None;
            itemButton.onClick.RemoveAllListeners();

            Text labelText = itemButton.GetComponentInChildren<Text>(true);
            if (labelText != null)
            {
                int referenceCount = TryGetReferenceCount(entry.storedPath);
                labelText.alignment = TextAnchor.LowerLeft;
                labelText.fontSize = 13;
                labelText.text = $"{entry.fileName}\n{GetTypeLabel(entry.resourceType)} | 寮曠敤 {referenceCount}";
            }

            Image background = itemButton.GetComponent<Image>();
            if (background != null)
            {
                background.preserveAspect = true;
            }

            ResourceItemView itemView = new ResourceItemView
            {
                Button = itemButton,
                Entry = entry,
                Background = background,
                Label = labelText
            };

            ApplyItemThumbnail(itemView);
            itemButton.onClick.AddListener(() => SelectResource(itemView.Entry));
            resourceItemViews.Add(itemView);
        }

        private void ApplyItemThumbnail(ResourceItemView itemView)
        {
            if (itemView.Background == null)
            {
                return;
            }

            itemView.ReleaseVisual();
            if (itemView.Entry.resourceType != ResourceType.Image)
            {
                itemView.Background.sprite = null;
                itemView.Background.color = GetFallbackItemColor(itemView.Entry.resourceType);
                return;
            }

            if (!SpritePreviewer.TryLoadThumbnailFromStoredPath(
                    itemView.Entry.storedPath,
                    ProjectLoader.CurrentProjectRootPath,
                    256,
                    out Texture2D texture,
                    out _))
            {
                itemView.Background.sprite = null;
                itemView.Background.color = GetFallbackItemColor(itemView.Entry.resourceType);
                return;
            }

            itemView.LoadedTexture = texture;
            itemView.LoadedSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f));
            itemView.Background.sprite = itemView.LoadedSprite;
            itemView.Background.color = Color.white;
        }

        private void SelectResource(ResourceEntry entry)
        {
            selectedResourceEntry = entry;
            UpdateResourceItemStyles();
            UpdateDetailState();
            UpdateActionButtons();
        }

        private void UpdateDetailState()
        {
            if (selectedResourceEntry == null)
            {
                selectedResourceTitleText.text = "鏈€夋嫨璧勬簮";
                selectedResourceDetailText.text = "璇蜂粠宸︿晶璧勬簮缃戞牸涓€夋嫨涓€涓祫婧愩€?";
                referenceSummaryText.text = "寮曠敤缁熻锛氬綋鍓嶆湭閫夋嫨璧勬簮銆?";
                detailPreviewer.ClearPreview("鏈€夋嫨璧勬簮");
                return;
            }

                referenceSummaryText.text = "Select a resource to view reference info.";
            selectedResourceDetailText.text =
                $"绫诲瀷锛歿GetTypeLabel(selectedResourceEntry.resourceType)}\n璺緞锛歿selectedResourceEntry.storedPath}\n澶у皬锛歿FormatFileSize(selectedResourceEntry.fileSizeBytes)}\n淇敼锛歿selectedResourceEntry.lastWriteTimeUtc}";
            UpdateReferenceSummary();
            RefreshDetailPreview();
        }
                referenceSummaryText.text = "The selected resource is not referenced in current project data.";
        private void UpdateReferenceSummary()
        {
            if (selectedResourceEntry == null)
            {
                referenceSummaryText.text = "寮曠敤缁熻锛氬綋鍓嶆湭閫夋嫨璧勬簮銆?";
                return;
            }

            if (!referenceInfos.TryGetValue(selectedResourceEntry.storedPath, out ResourceReferenceInfo referenceInfo))
            {
                referenceSummaryText.text = "寮曠敤缁熻锛氬綋鍓嶈祫婧愭湭琚换浣曞凡鐭ラ厤缃紩鐢ㄣ€?";
                return;
            }

            string summary = $"寮曠敤缁熻锛氬叡 {referenceInfo.totalReferenceCount} 澶勫紩鐢ㄣ€?";
            int previewCount = Mathf.Min(3, referenceInfo.referenceItems.Count);
            for (int index = 0; index < previewCount; index++)
            {
                ResourceReferenceItem item = referenceInfo.referenceItems[index];
                summary += $"\n{index + 1}. {item.sourceType} / {item.sourceName} / {item.fieldName}";
            }

            if (referenceInfo.referenceItems.Count > previewCount)
            {
                summary += $"\n杩樻湁 {referenceInfo.referenceItems.Count - previewCount} 澶勫紩鐢ㄦ湭灞曠ず";
            }

            referenceSummaryText.text = summary;
        }

        private void RefreshDetailPreview()
        {
            StopPreviewAudio();
            if (selectedResourceEntry == null)
            {
                detailPreviewer.ClearPreview("鏈€夋嫨璧勬簮");
                return;
            }

            switch (selectedResourceEntry.resourceType)
            {
                case ResourceType.Image:
                    if (!detailPreviewer.TryPreviewStoredPath(
                            selectedResourceEntry.storedPath,
                            ProjectLoader.CurrentProjectRootPath,
                            out string imageError))
                    {
                        ShowStatus(imageError, true);
                    }

                    break;

                case ResourceType.Audio:
                    detailPreviewer.ClearPreview("闊抽璧勬簮鍙€氳繃鈥滈瑙?鎾斁鈥濇寜閽瘯鍚€?");
                    break;

                default:
                    detailPreviewer.ClearPreview("褰撳墠璧勬簮绫诲瀷鏆傛棤缂╃暐鍥鹃瑙堛€?");
                    break;
            }
        }

        private void HandleConfirmSelectClicked()
        {
            if (selectedResourceEntry == null)
            {
                ShowStatus("璇峰厛閫夋嫨瑕佸洖鍐欑殑璧勬簮銆?", true);
                return;
            }

            string selectedStoredPath = selectedResourceEntry.storedPath;
            Action<string> callback = confirmSelectionCallback;
            Hide();
            callback?.Invoke(selectedStoredPath);
        }

        private void HandlePreviewActionClicked()
        {
            if (selectedResourceEntry == null)
            {
                ShowStatus("璇峰厛閫夋嫨瑕侀瑙堢殑璧勬簮銆?", true);
                return;
            }

            if (selectedResourceEntry.resourceType != ResourceType.Audio)
            {
                ShowStatus("褰撳墠鏉愯川宸插湪鍙充晶璇︽儏鍖洪瑙堬紝闊抽绱犳潗鎵嶉渶瑕佺偣鍑绘挱鏀俱€?");
                return;
            }

            if (previewAudioSource != null && previewAudioSource.isPlaying)
            {
                StopPreviewAudio();
                ShowStatus("宸插仠姝㈤煶棰戦瑙堛€?");
                return;
            }

            if (previewAudioCoroutine != null)
            {
                StopCoroutine(previewAudioCoroutine);
            }

            previewAudioCoroutine = StartCoroutine(PlaySelectedAudioPreview());
        }

        private IEnumerator PlaySelectedAudioPreview()
        {
            string absolutePath = SpritePreviewer.ResolveStoredAssetAbsolutePath(
                selectedResourceEntry.storedPath,
                ProjectLoader.CurrentProjectRootPath);
            if (string.IsNullOrWhiteSpace(absolutePath) || !FileManager.Exists(absolutePath))
            {
                ShowStatus("鏈壘鍒拌棰勮鐨勯煶棰戞枃浠躲€?", true);
                yield break;
            }

            using (UnityWebRequest request =
                   UnityWebRequestMultimedia.GetAudioClip($"file:///{absolutePath.Replace("\\", "/")}", AudioType.UNKNOWN))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    ShowStatus($"闊抽棰勮澶辫触锛歿request.error}", true);
                    yield break;
                }
                ShowStatus($"Playing audio preview: {selectedResourceEntry.fileName}");
                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    ShowStatus("闊抽棰勮澶辫触锛氭湭杩斿洖鍙挱鏀剧殑闊抽鏁版嵁銆?", true);
                    yield break;
                }

                previewAudioSource.clip = clip;
                previewAudioSource.loop = false;
                previewAudioSource.Play();
                ShowStatus($"姝ｅ湪棰勮闊抽锛歿selectedResourceEntry.fileName}");
            }
        }

        private void StopPreviewAudio()
        {
            if (previewAudioCoroutine != null)
            {
                StopCoroutine(previewAudioCoroutine);
                previewAudioCoroutine = null;
            }
            // ??????????????????????????????????
            if (previewAudioSource.clip != null)
            {
                Destroy(previewAudioSource.clip);
            }

            }

            if (previewAudioSource.isPlaying)
            {
                previewAudioSource.Stop();
            }

            // 用途：试听音频由运行时动态加载，停止时主动释放剪辑，避免频繁打开弹层后内存累积。
            if (previewAudioSource.clip != null)
            {
                Destroy(previewAudioSource.clip);
            }

            previewAudioSource.clip = null;
        }

        private void UpdateActionButtons()
        {
            bool hasSelection = selectedResourceEntry != null;
            confirmSelectButton.interactable = hasSelection;
            cancelButton.interactable = true;
            refreshResourceButton.interactable = !string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath);
            previewActionButton.interactable = hasSelection && selectedResourceEntry.resourceType == ResourceType.Audio;

            if (previewActionButton != null)
            {
                SetButtonLabel(previewActionButton, hasSelection && selectedResourceEntry.resourceType == ResourceType.Audio
                    ? "棰勮/鎾斁"
                    : "闊抽棰勮");
            }
        }

        private void UpdateResourceItemStyles()
        {
            for (int i = 0; i < resourceItemViews.Count; i++)
            {
                ResourceItemView itemView = resourceItemViews[i];
                if (itemView.Background == null)
                {
                    continue;
                }

                bool isSelected = selectedResourceEntry != null &&
                                  string.Equals(selectedResourceEntry.storedPath, itemView.Entry.storedPath,
                                      StringComparison.OrdinalIgnoreCase);
                itemView.Background.color = isSelected && itemView.LoadedSprite == null
                    ? new Color(0.31f, 0.64f, 0.96f, 1f)
                    : (itemView.LoadedSprite != null ? Color.white : GetFallbackItemColor(itemView.Entry.resourceType));
            }
        }

        private void UpdateTypeTabStyles()
        {
            for (int i = 0; i < resourceTabViews.Count; i++)
            {
                ResourceTabView tabView = resourceTabViews[i];
                Image image = tabView.Button != null ? tabView.Button.GetComponent<Image>() : null;
                if (image == null)
                {
                    continue;
                }

                bool isSelected = tabView.Filter == activeTypeFilter;
                image.color = isSelected
                    ? new Color(0.24f, 0.58f, 0.88f, 1f)
                    : new Color(0.16f, 0.2f, 0.28f, 0.96f);
            }
        }

        private void UpdateTypeTabsVisibility()
        {
            if (typeTabsRoot == null)
            {
                return;
            }

            typeTabsRoot.gameObject.SetActive(!lockedResourceType.HasValue);
        }

        private void CreateTypeTab(ResourceTypeFilter filter, string label)
        {
            Button tabButton = Instantiate(typeTabButtonTemplate, typeTabsRoot);
            tabButton.gameObject.name = $"{label}OverlayTypeTabButton";
            tabButton.gameObject.SetActive(true);
            tabButton.onClick.RemoveAllListeners();
            tabButton.onClick.AddListener(() =>
            {
                activeTypeFilter = filter;
                ApplyFiltersAndRefreshList(keepSelection: true);
            });

            Text text = tabButton.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.text = label;
                text.fontSize = 14;
            }

            resourceTabViews.Add(new ResourceTabView
            {
                Button = tabButton,
                Filter = filter
            });
        }

        private void ClearTypeTabs()
        {
            for (int i = typeTabsRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = typeTabsRoot.GetChild(i);
                if (child == typeTabButtonTemplate.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }

            resourceTabViews.Clear();
        }

        private void ClearResourceListItems()
        {
            for (int i = resourceListContent.childCount - 1; i >= 0; i--)
            {
                Transform child = resourceListContent.GetChild(i);
                if (child == resourceItemTemplate.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }

            ReleaseResourceItemVisuals();
        }

        private void ReleaseResourceItemVisuals()
        {
            for (int i = 0; i < resourceItemViews.Count; i++)
            {
                resourceItemViews[i].ReleaseVisual();
            }
        }

        private bool MatchesTypeFilter(ResourceEntry entry)
        {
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
            if (string.IsNullOrWhiteSpace(keyword))
            {
                return true;
            }

            return entry.fileName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   entry.storedPath.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private int TryGetReferenceCount(string storedPath)
        {
            return referenceInfos.TryGetValue(storedPath, out ResourceReferenceInfo referenceInfo)
                ? referenceInfo.totalReferenceCount
                : 0;
        }

        private static ResourceTypeFilter ConvertToTypeFilter(ResourceType? resourceType)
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

                case ResourceType.Other:
                    return ResourceTypeFilter.Other;

                default:
                    return ResourceTypeFilter.All;
            }
        }

        private string NormalizeSelectionPath(string storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath))
            {
                return string.Empty;
            }

            string trimmedPath = storedPath.Trim();
            if (Path.IsPathRooted(trimmedPath))
            {
                string normalizedAbsolutePath = PathManager.NormalizePath(trimmedPath);
                return PathManager.IsPathUnderRoot(ProjectLoader.CurrentProjectRootPath, normalizedAbsolutePath)
                    ? PathManager.GetRelativePath(ProjectLoader.CurrentProjectRootPath, normalizedAbsolutePath)
                    : normalizedAbsolutePath;
            }

            return trimmedPath.Replace('\\', '/');
        }

        private static string GetTypeLabel(ResourceType resourceType)
        {
            switch (resourceType)
            {
                case ResourceType.Image:
                    return "鍥剧墖";

                case ResourceType.Audio:
                    return "闊抽";

                default:
                    return "鍏朵粬";
            }
        }

        private static Color GetFallbackItemColor(ResourceType resourceType)
        {
            switch (resourceType)
            {
                case ResourceType.Image:
                    return new Color(0.22f, 0.36f, 0.58f, 0.95f);

                case ResourceType.Audio:
                    return new Color(0.24f, 0.48f, 0.34f, 0.95f);

                default:
                    return new Color(0.36f, 0.3f, 0.22f, 0.95f);
            }
        }

        private void ShowStatus(string message, bool isError = false)
        {
            if (resourceStatusText == null)
            {
                return;
            }

            resourceStatusText.text = message ?? string.Empty;
            resourceStatusText.color = isError
                ? new Color(1f, 0.58f, 0.58f, 1f)
                : new Color(0.76f, 0.88f, 1f, 1f);
        }

        private static string FormatFileSize(long fileSizeBytes)
        {
            if (fileSizeBytes < 1024)
            {
                return $"{fileSizeBytes} B";
            }

            if (fileSizeBytes < 1024 * 1024)
            {
                return $"{fileSizeBytes / 1024f:F1} KB";
            }

            return $"{fileSizeBytes / (1024f * 1024f):F1} MB";
        }

        private static string SanitizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Resource";
            }

            return value.Replace(" ", "_").Replace(".", "_").Replace("/", "_").Replace("\\", "_");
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
            }
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"鏈壘鍒拌祫婧愰€夋嫨寮瑰眰鑺傜偣: {path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"璧勬簮閫夋嫨寮瑰眰鑺傜偣缂哄皯缁勪欢 {typeof(T).Name}: {path}");
            }

            return component;
        }

        private T TryRequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            return target != null ? target.GetComponent<T>() : null;
        }

        private T TryRequireChildFromCandidates<T>(params string[] paths) where T : Component
        {
            for (int i = 0; i < paths.Length; i++)
            {
                T component = TryRequireChild<T>(paths[i]);
                if (component != null)
                {
                    return component;
                }
            }

            throw new InvalidOperationException($"鏈壘鍒拌祫婧愰€夋嫨寮瑰眰鑺傜偣缁勪欢 {typeof(T).Name}銆?");
        }

        private T FindPreferredChildWithComponent<T>(string parentPath, string childName, Predicate<Transform> predicate)
            where T : Component
        {
            Transform parent = transform.Find(parentPath);
            if (parent == null)
            {
                throw new InvalidOperationException($"鏈壘鍒拌祫婧愰€夋嫨寮瑰眰鐖惰妭鐐? {parentPath}");
            }

            Transform fallback = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (!string.Equals(child.name, childName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (fallback == null)
                {
                    fallback = child;
                }

                if (predicate != null && !predicate(child))
                {
                    continue;
                }

                T component = child.GetComponent<T>();
                if (component != null)
                {
                    return component;
                }
            }

            if (fallback != null)
            {
                T fallbackComponent = fallback.GetComponent<T>();
                if (fallbackComponent != null)
                {
                    return fallbackComponent;
                }
            }

            throw new InvalidOperationException($"鏈壘鍒拌祫婧愰€夋嫨寮瑰眰鑺傜偣缁勪欢 {typeof(T).Name}: {parentPath}/{childName}");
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
            public Text Label;
            public Texture2D LoadedTexture;
            public Sprite LoadedSprite;

            public void ReleaseVisual()
            {
                if (LoadedSprite != null)
                {
                    Destroy(LoadedSprite);
                    LoadedSprite = null;
                }

                if (LoadedTexture != null)
                {
                    Destroy(LoadedTexture);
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
#endif
