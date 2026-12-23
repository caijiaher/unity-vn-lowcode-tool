using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;

namespace VisualNovelTool.Runtime.Characters.UI
{
    public sealed class CharacterListPanel : MonoBehaviour
    {
        // 该开关仅用于开发阶段自动回归“创建角色 -> 配置表情 -> 保存”流程，默认应保持关闭。
        [SerializeField] private bool autoRunCharacterIntegrationTestOnStart;

        // 角色管理根面板来自场景固定 UGUI，运行时仅负责填充和刷新内容。
        private RectTransform characterManagementRoot;

        // 列表内容容器用于承载角色条目模板克隆结果。
        private RectTransform characterListContent;

        // 角色条目模板按钮固定存在于场景中，运行时按数据克隆。
        private Button characterListItemTemplate;

        // 搜索输入框用于按角色 ID 或名称过滤列表。
        private InputField characterSearchInputField;

        // 详情区文本用于回显当前选中角色的关键信息。
        private Text selectedCharacterTitleText;
        private Text selectedCharacterDetailText;
        private Text characterStatusText;

        // 预览图支持 RawImage 或 Image，两者至少存在一个即可展示缩略图。
        private RawImage portraitPreviewRawImage;
        private Image portraitPreviewImage;

        private Button refreshCharacterButton;
        private Button openCharacterConfigButton;

        private readonly List<CharacterItemView> characterItemViews = new List<CharacterItemView>();

        private ProjectLoader projectLoader;
        private CharacterCreator characterCreator;
        private CharacterConfigPanel characterConfigPanel;
        private CharacterEntry selectedCharacterEntry;

        // 预览器统一处理缩略图生成和资源释放，避免列表面板重复维护贴图生命周期。
        private SpritePreviewer portraitPreviewer;

        private IEnumerator Start()
        {
            InitializeDependencies();
            CacheUiReferences();
            PrepareRuntimeUiState();
            RefreshCharacterList();

            yield return null;

            if (autoRunCharacterIntegrationTestOnStart)
            {
                Debug.Log("CharacterListPanel integration test started.", this);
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

            if (characterCreator != null)
            {
                characterCreator.CharacterCreated -= HandleCharacterCreated;
                characterCreator.CharacterCreateFailed -= HandleCharacterCreateFailed;
            }

            portraitPreviewer?.Release();
        }

        private void InitializeDependencies()
        {
            projectLoader = GetComponent<ProjectLoader>() ?? gameObject.AddComponent<ProjectLoader>();
            characterCreator = GetComponent<CharacterCreator>() ?? gameObject.AddComponent<CharacterCreator>();
            characterConfigPanel = GetComponent<CharacterConfigPanel>() ?? gameObject.AddComponent<CharacterConfigPanel>();

            projectLoader.ProjectLoaded -= HandleProjectLoaded;
            projectLoader.ProjectLoaded += HandleProjectLoaded;
            projectLoader.ProjectCleared -= HandleProjectCleared;
            projectLoader.ProjectCleared += HandleProjectCleared;

            characterCreator.CharacterCreated -= HandleCharacterCreated;
            characterCreator.CharacterCreated += HandleCharacterCreated;
            characterCreator.CharacterCreateFailed -= HandleCharacterCreateFailed;
            characterCreator.CharacterCreateFailed += HandleCharacterCreateFailed;

            characterCreator.Initialize();
            characterConfigPanel.Initialize();
        }

        private void CacheUiReferences()
        {
            characterManagementRoot = RequireChild<RectTransform>("WorkspaceRoot/CharacterManagementRoot");
            characterListContent = RequireChild<RectTransform>("WorkspaceRoot/CharacterManagementRoot/CharacterListSection/CharacterListScrollView/Viewport/Content");
            characterListItemTemplate = RequireChild<Button>("WorkspaceRoot/CharacterManagementRoot/CharacterListSection/CharacterListScrollView/Viewport/Content/CharacterListItemTemplate");
            selectedCharacterTitleText = RequireChild<Text>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/SelectedCharacterTitleText");
            selectedCharacterDetailText = RequireChild<Text>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/SelectedCharacterDetailText");
            characterStatusText = RequireChild<Text>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/CharacterStatusText");
            refreshCharacterButton = RequireChild<Button>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/CharacterActionButtonsRoot/RefreshCharacterButton");
            openCharacterConfigButton = RequireChild<Button>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/CharacterActionButtonsRoot/OpenCharacterConfigButton");

            characterSearchInputField = TryRequireChild<InputField>("WorkspaceRoot/CharacterManagementRoot/CharacterListSection/CharacterSearchInputField");
            portraitPreviewRawImage = TryRequireChild<RawImage>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/PortraitPreviewRawImage");
            portraitPreviewImage = TryRequireChild<Image>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/PortraitPreviewImage");

            if (characterSearchInputField != null)
            {
                characterSearchInputField.onValueChanged.RemoveAllListeners();
                characterSearchInputField.onValueChanged.AddListener(_ => RefreshCharacterList(GetSelectedCharacterFilePath()));
            }

            refreshCharacterButton.onClick.RemoveAllListeners();
            refreshCharacterButton.onClick.AddListener(() => RefreshCharacterList(GetSelectedCharacterFilePath()));

            openCharacterConfigButton.onClick.RemoveAllListeners();
            openCharacterConfigButton.onClick.AddListener(OpenSelectedCharacterConfig);
        }

        private void PrepareRuntimeUiState()
        {
            characterManagementRoot.gameObject.SetActive(true);
            characterListItemTemplate.gameObject.SetActive(false);

            portraitPreviewer = new SpritePreviewer();
            portraitPreviewer.Initialize(portraitPreviewRawImage, portraitPreviewImage, null, 256);

            SelectCharacter(null);
            UpdateActionButtons();
            ShowStatus("请先打开项目并创建角色。");
            characterCreator.SetInteractable(!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath));
        }

        private void HandleProjectLoaded(ProjectConfig projectConfig, string projectRootPath)
        {
            characterCreator.SetInteractable(true);
            RefreshCharacterList();
            ShowStatus($"已加载角色目录: {PathManager.GetProjectCharacterConfigsDirectoryByRoot(projectRootPath)}");
        }

        private void HandleProjectCleared()
        {
            characterCreator.SetInteractable(false);
            characterCreator.ClearInput();
            selectedCharacterEntry = null;
            RefreshCharacterList();
        }

        private void HandleCharacterCreated(CharacterCreationResult result)
        {
            RefreshCharacterList(result.CharacterFilePath);
            ShowStatus($"角色创建成功: {result.CharacterConfig.characterName}");
        }

        private void HandleCharacterCreateFailed(string errorMessage)
        {
            ShowStatus(errorMessage, true);
        }

        private void OpenSelectedCharacterConfig()
        {
            if (selectedCharacterEntry == null)
            {
                ShowStatus("请先选择要配置的角色。", true);
                return;
            }

            CharacterEntry entry = selectedCharacterEntry;
            characterConfigPanel.Show(
                entry.CharacterConfig,
                entry.CharacterFilePath,
                savedCharacterConfig =>
                {
                    RefreshCharacterList(entry.CharacterFilePath);
                    ShowStatus($"角色配置已保存: {savedCharacterConfig.characterName}");
                },
                errorMessage => ShowStatus(errorMessage, true));
        }

        private void RefreshCharacterList()
        {
            RefreshCharacterList(null);
        }

        // 每次刷新都会重读当前项目角色目录，并尽量恢复之前选中的角色，减少配置往返时的焦点丢失。
        private void RefreshCharacterList(string preferredCharacterFilePath)
        {
            ClearCharacterListItems();
            characterItemViews.Clear();

            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                SelectCharacter(null);
                ShowStatus("请先从项目浏览器打开一个项目。");
                return;
            }

            string characterDirectoryPath = PathManager.GetProjectCharacterConfigsDirectoryByRoot(projectRootPath);
            DirectoryManager.CreateDirectory(characterDirectoryPath);

            List<CharacterEntry> entries = LoadCharacterEntries(projectRootPath);
            if (entries.Count == 0)
            {
                SelectCharacter(null);
                ShowStatus($"当前项目还没有角色: {characterDirectoryPath}");
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                CreateCharacterListItem(entries[i]);
            }

            string selectedCharacterFilePath = !string.IsNullOrWhiteSpace(preferredCharacterFilePath)
                ? PathManager.NormalizePath(preferredCharacterFilePath)
                : GetSelectedCharacterFilePath();

            CharacterEntry targetEntry = entries.Find(entry => PathsEqual(entry.CharacterFilePath, selectedCharacterFilePath));
            SelectCharacter(targetEntry ?? entries[0]);
            ShowStatus($"角色列表已刷新，共 {entries.Count} 项。");
        }

        private List<CharacterEntry> LoadCharacterEntries(string projectRootPath)
        {
            List<CharacterEntry> entries = new List<CharacterEntry>();
            string characterDirectoryPath = PathManager.GetProjectCharacterConfigsDirectoryByRoot(projectRootPath);
            string[] characterFiles = DirectoryManager.GetFiles(characterDirectoryPath, "*.json", false);

            string keyword = characterSearchInputField != null
                ? characterSearchInputField.text?.Trim() ?? string.Empty
                : string.Empty;

            for (int i = 0; i < characterFiles.Length; i++)
            {
                if (!FileManager.TryReadJson(characterFiles[i], out CharacterConfig characterConfig) || characterConfig == null)
                {
                    continue;
                }

                if (!characterConfig.IsValid())
                {
                    continue;
                }

                if (!MatchesSearch(characterConfig, keyword))
                {
                    continue;
                }

                entries.Add(new CharacterEntry
                {
                    CharacterFilePath = characterFiles[i],
                    CharacterConfig = characterConfig
                });
            }

            entries.Sort(CompareCharacterEntries);
            return entries;
        }

        private bool MatchesSearch(CharacterConfig characterConfig, string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
            {
                return true;
            }

            return characterConfig.characterName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
                   || characterConfig.characterId.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void CreateCharacterListItem(CharacterEntry entry)
        {
            Button itemButton = Instantiate(characterListItemTemplate, characterListContent);
            itemButton.gameObject.name = $"CharacterItem_{entry.CharacterConfig.characterId}";
            itemButton.gameObject.SetActive(true);
            itemButton.onClick.RemoveAllListeners();
            itemButton.transition = Selectable.Transition.None;

            Text labelText = itemButton.GetComponentInChildren<Text>(true);
            if (labelText != null)
            {
                int expressionCount = entry.CharacterConfig.expressions != null ? entry.CharacterConfig.expressions.Count : 0;
                labelText.alignment = TextAnchor.MiddleLeft;
                labelText.fontSize = 18;
                labelText.text = $"{entry.CharacterConfig.characterName}\nID {entry.CharacterConfig.characterId}  |  表情 {expressionCount}";
            }

            Image background = itemButton.GetComponent<Image>();
            if (background != null)
            {
                background.color = new Color(0.16f, 0.2f, 0.28f, 0.96f);
            }

            CharacterItemView itemView = new CharacterItemView
            {
                Button = itemButton,
                Entry = entry
            };

            itemButton.onClick.AddListener(() => SelectCharacter(itemView.Entry));
            characterItemViews.Add(itemView);
        }

        // 选中角色后同步更新右侧详情和缩略图，避免信息区与列表选中态不一致。
        private void SelectCharacter(CharacterEntry entry)
        {
            selectedCharacterEntry = entry;
            UpdateDetailState();
            UpdateCharacterItemStyles();
            UpdateActionButtons();
            RefreshPortraitPreview();
        }

        private void UpdateDetailState()
        {
            if (selectedCharacterEntry == null)
            {
                selectedCharacterTitleText.text = "未选择角色";
                selectedCharacterDetailText.text =
                    $"角色目录:\n{GetCurrentCharacterDirectory()}\n\n" +
                    "请先创建角色，或从左侧列表中选择一个角色进行配置。";
                return;
            }

            CharacterConfig config = selectedCharacterEntry.CharacterConfig;
            int expressionCount = config.expressions != null ? config.expressions.Count : 0;
            selectedCharacterTitleText.text = config.characterName;
            selectedCharacterDetailText.text =
                $"角色 ID: {config.characterId}\n" +
                $"角色名称: {config.characterName}\n" +
                $"立绘路径: {GetDisplayValue(config.portraitAssetPath)}\n" +
                $"表情数量: {expressionCount}\n" +
                $"创建时间: {config.createdAt}\n" +
                $"更新时间: {config.updatedAt}\n" +
                $"文件路径: {selectedCharacterEntry.CharacterFilePath}";
        }

        private void UpdateCharacterItemStyles()
        {
            for (int i = 0; i < characterItemViews.Count; i++)
            {
                CharacterItemView itemView = characterItemViews[i];
                bool isSelected = selectedCharacterEntry != null &&
                                  PathsEqual(itemView.Entry.CharacterFilePath, selectedCharacterEntry.CharacterFilePath);

                Image background = itemView.Button.GetComponent<Image>();
                if (background != null)
                {
                    background.color = isSelected
                        ? new Color(0.24f, 0.47f, 0.78f, 1f)
                        : new Color(0.16f, 0.2f, 0.28f, 0.96f);
                }
            }
        }

        private void UpdateActionButtons()
        {
            bool hasSelection = selectedCharacterEntry != null;
            openCharacterConfigButton.interactable = hasSelection;
            refreshCharacterButton.interactable = true;
        }

        private void RefreshPortraitPreview()
        {
            if (portraitPreviewer == null)
            {
                return;
            }

            string portraitPath = selectedCharacterEntry != null
                ? selectedCharacterEntry.CharacterConfig.portraitAssetPath
                : string.Empty;

            if (!portraitPreviewer.TryPreviewStoredPath(
                    portraitPath,
                    ProjectLoader.CurrentProjectRootPath,
                    out _))
            {
                portraitPreviewer.ClearPreview();
            }
        }

        private void ClearCharacterListItems()
        {
            for (int i = characterListContent.childCount - 1; i >= 0; i--)
            {
                Transform child = characterListContent.GetChild(i);
                if (child == characterListItemTemplate.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }
        }

        private int CompareCharacterEntries(CharacterEntry left, CharacterEntry right)
        {
            int nameCompare = string.Compare(
                left.CharacterConfig.characterName,
                right.CharacterConfig.characterName,
                StringComparison.OrdinalIgnoreCase);
            if (nameCompare != 0)
            {
                return nameCompare;
            }

            return string.Compare(
                left.CharacterConfig.characterId,
                right.CharacterConfig.characterId,
                StringComparison.OrdinalIgnoreCase);
        }

        private string GetSelectedCharacterFilePath()
        {
            return selectedCharacterEntry != null ? selectedCharacterEntry.CharacterFilePath : string.Empty;
        }

        private string GetCurrentCharacterDirectory()
        {
            return !string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath)
                ? PathManager.GetProjectCharacterConfigsDirectoryByRoot(ProjectLoader.CurrentProjectRootPath)
                : "当前未打开项目";
        }

        private string GetDisplayValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "未设置" : value;
        }

        private bool PathsEqual(string left, string right)
        {
            return string.Equals(
                PathManager.NormalizePath(left),
                PathManager.NormalizePath(right),
                StringComparison.OrdinalIgnoreCase);
        }

        // 高频状态仅更新 UI 文案，避免把正常提示持续刷到 Console；错误场景才输出日志。
        private void ShowStatus(string message, bool isError = false)
        {
            characterStatusText.color = isError
                ? new Color(0.96f, 0.45f, 0.45f, 1f)
                : new Color(0.95f, 0.81f, 0.41f, 1f);
            characterStatusText.text = message;

            if (isError)
            {
                Debug.LogError(message, this);
            }
        }

        // 联调测试会临时创建独立项目并走完整角色流程，最后回滚工具配置与项目状态，避免污染真实数据。
        private void RunIntegrationTest()
        {
            string originalProjectRootPath = ProjectLoader.CurrentProjectRootPath;
            ToolsConfig originalToolsConfig = CloneToolsConfig(ToolsConfig.Load());
            string testProjectRootPath = string.Empty;
            string createdCharacterFilePath = string.Empty;
            string createdPortraitPath = string.Empty;
            Texture2D generatedThumbnailTexture = null;

            try
            {
                testProjectRootPath = PathManager.Combine(
                    PathManager.TempRootPath,
                    "CharacterIntegration",
                    $"CharacterFlow_{DateTime.Now:yyyyMMdd_HHmmss}");

                if (!TryCreateTemporaryProjectForTest(testProjectRootPath, out _, out string createProjectError))
                {
                    ShowStatus($"角色联调测试失败：临时项目创建失败。{createProjectError}", true);
                    return;
                }

                if (!projectLoader.TryLoadProject(testProjectRootPath, out _, out string loadError))
                {
                    ShowStatus($"角色联调测试失败：加载临时项目失败。{loadError}", true);
                    return;
                }

                Debug.Log($"[PASS] 加载临时项目成功: {testProjectRootPath}", this);

                if (!characterCreator.TryCreateCharacter(
                        testProjectRootPath,
                        $"hero_{DateTime.Now:HHmmss}",
                        "联调角色",
                        out CharacterCreationResult creationResult,
                        out string createCharacterError))
                {
                    ShowStatus($"角色联调测试失败：创建角色失败。{createCharacterError}", true);
                    return;
                }

                createdCharacterFilePath = creationResult.CharacterFilePath;
                Debug.Log($"[PASS] 创建角色成功: {creationResult.CharacterConfig.characterName}", this);

                createdPortraitPath = PathManager.Combine(
                    PathManager.GetProjectAssetsDirectoryByRoot(testProjectRootPath),
                    "Characters",
                    "happy.png");
                if (!TryCreateTestPortraitPng(createdPortraitPath, out string createPortraitError))
                {
                    ShowStatus($"角色联调测试失败：测试立绘生成失败。{createPortraitError}", true);
                    return;
                }

                string storedPortraitPath = PathManager.GetRelativePath(testProjectRootPath, createdPortraitPath);
                CharacterConfig editingConfig = creationResult.CharacterConfig.Clone();
                editingConfig.portraitAssetPath = storedPortraitPath;

                ExpressionManager expressionManager = new ExpressionManager();
                expressionManager.BindCharacter(editingConfig);
                expressionManager.SetEditingExpressionAssetPath(storedPortraitPath);
                if (!expressionManager.TryAddOrUpdateExpression(
                        "happy",
                        "开心",
                        out bool isUpdate,
                        out CharacterExpressionConfig savedExpression,
                        out string expressionError))
                {
                    ShowStatus($"角色联调测试失败：表情写入失败。{expressionError}", true);
                    return;
                }

                if (isUpdate)
                {
                    ShowStatus("角色联调测试失败：首次写入表情不应走更新分支。", true);
                    return;
                }

                Debug.Log($"[PASS] 表情新增成功: {savedExpression.expressionName}", this);

                if (!characterConfigPanel.TrySaveCharacterConfig(
                        createdCharacterFilePath,
                        editingConfig,
                        out CharacterConfig savedCharacterConfig,
                        out string saveError))
                {
                    ShowStatus($"角色联调测试失败：保存角色配置失败。{saveError}", true);
                    return;
                }

                if (!FileManager.TryReadJson(createdCharacterFilePath, out CharacterConfig reloadedCharacterConfig)
                    || reloadedCharacterConfig == null)
                {
                    ShowStatus("角色联调测试失败：保存后无法重新读取角色配置。", true);
                    return;
                }

                if (reloadedCharacterConfig.expressions == null
                    || reloadedCharacterConfig.expressions.Count != 1
                    || !string.Equals(reloadedCharacterConfig.expressions[0].expressionId, "happy", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedCharacterConfig.expressions[0].expressionName, "开心", StringComparison.Ordinal)
                    || !string.Equals(reloadedCharacterConfig.expressions[0].expressionAssetPath, storedPortraitPath, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(reloadedCharacterConfig.portraitAssetPath, storedPortraitPath, StringComparison.OrdinalIgnoreCase))
                {
                    ShowStatus("角色联调测试失败：角色配置保存结果与预期不一致。", true);
                    return;
                }

                Debug.Log($"[PASS] 角色配置保存成功: {savedCharacterConfig.characterName}", this);

                if (!SpritePreviewer.TryLoadThumbnailFromStoredPath(
                        reloadedCharacterConfig.portraitAssetPath,
                        testProjectRootPath,
                        128,
                        out generatedThumbnailTexture,
                        out string thumbnailError))
                {
                    ShowStatus($"角色联调测试失败：缩略图生成失败。{thumbnailError}", true);
                    return;
                }

                if (generatedThumbnailTexture.width > 128 || generatedThumbnailTexture.height > 128)
                {
                    ShowStatus("角色联调测试失败：缩略图尺寸超过限制。", true);
                    return;
                }

                Debug.Log($"[PASS] 缩略图生成成功: {generatedThumbnailTexture.width}x{generatedThumbnailTexture.height}", this);
                ShowStatus("角色联调测试通过：创建 -> 配置表情 -> 保存流程完成。");
                RefreshCharacterList(createdCharacterFilePath);
            }
            catch (Exception exception)
            {
                ShowStatus($"角色联调测试异常：{exception.Message}", true);
                Debug.LogException(exception, this);
            }
            finally
            {
                if (generatedThumbnailTexture != null)
                {
                    Destroy(generatedThumbnailTexture);
                }

                FileManager.DeleteFile(createdCharacterFilePath);
                FileManager.DeleteFile(createdPortraitPath);

                if (DirectoryManager.Exists(testProjectRootPath))
                {
                    DirectoryManager.DeleteDirectory(testProjectRootPath, true);
                }

                FileManager.WriteJson(PathManager.ToolsConfigPath, originalToolsConfig);
                projectLoader.ClearLoadedProject();

                if (!string.IsNullOrWhiteSpace(originalProjectRootPath) && DirectoryManager.Exists(originalProjectRootPath))
                {
                    projectLoader.TryLoadProject(originalProjectRootPath, out _, out _);
                }

                if (characterSearchInputField != null)
                {
                    characterSearchInputField.text = string.Empty;
                }

                RefreshCharacterList();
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
                DirectoryManager.CreateDirectory(PathManager.GetProjectScenarioDirectoryByRoot(projectRootPath));
                DirectoryManager.CreateDirectory(PathManager.GetProjectCharacterConfigsDirectoryByRoot(projectRootPath));

                projectConfig = ProjectConfig.CreateNew(
                    $"角色联调项目_{DateTime.Now:HHmmss}",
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

        // 联调图片在运行时动态生成，确保测试不依赖仓库内固定素材，流程可重复执行且可清理。
        private bool TryCreateTestPortraitPng(string outputPath, out string errorMessage)
        {
            errorMessage = string.Empty;
            Texture2D texture = null;

            try
            {
                string parentDirectory = Path.GetDirectoryName(outputPath);
                DirectoryManager.CreateDirectory(parentDirectory);

                texture = new Texture2D(80, 80, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[80 * 80];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = new Color(0.24f, 0.72f, 0.94f, 1f);
                }

                texture.SetPixels(pixels);
                texture.Apply(false, false);

                byte[] pngBytes = texture.EncodeToPNG();
                if (pngBytes == null || pngBytes.Length == 0)
                {
                    errorMessage = "生成 PNG 数据失败。";
                    return false;
                }

                File.WriteAllBytes(outputPath, pngBytes);
                return true;
            }
            catch (Exception exception)
            {
                errorMessage = exception.Message;
                return false;
            }
            finally
            {
                if (texture != null)
                {
                    Destroy(texture);
                }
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

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到角色列表节点: {path}");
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

        private sealed class CharacterEntry
        {
            public string CharacterFilePath;
            public CharacterConfig CharacterConfig;
        }

        private sealed class CharacterItemView
        {
            public Button Button;
            public CharacterEntry Entry;
        }
    }
}
