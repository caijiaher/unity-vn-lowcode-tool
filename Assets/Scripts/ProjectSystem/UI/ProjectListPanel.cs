using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Scenes;
using VisualNovelTool.Runtime.Scenes.Execution;
using VisualNovelTool.Runtime.Scenes.UI;

namespace VisualNovelTool.Runtime.Projects.UI
{
    public sealed class ProjectListPanel : MonoBehaviour
    {
        // 该开关只用于开发阶段自动回归“新建→打开→删除”主流程，默认应保持关闭。
        [SerializeField] private bool autoRunIntegrationTestOnStart;

        // 浏览器根面板直接来自场景固定 UGUI，运行时只负责显隐和数据填充。
        private RectTransform browserRoot;

        // 主界面占位根面板用于确认项目打开后已进入工作区。
        private RectTransform workspaceRoot;

        // 弹窗层统一承载新建项目和删除确认对话框。
        private RectTransform modalLayer;

        // 项目列表内容容器负责承载运行时生成的数据项按钮。
        private RectTransform projectListContent;

        // 项目列表模板按钮固定存在于场景中，运行时通过克隆它来显示每个项目。
        private Button projectListItemTemplate;

        // 项目状态文本用于反馈创建、加载、删除和刷新结果。
        private Text statusText;

        // 详情标题文本用于高亮当前选中的项目。
        private Text selectedProjectTitleText;

        // 详情说明文本用于显示作者、模板和分辨率等项目元数据。
        private Text selectedProjectDetailText;

        // 工作区信息文本用于验证打开项目后已正确进入主界面。
        private Text workspaceInfoText;

        private Button openProjectButton;
        private Button deleteProjectButton;
        private Button refreshProjectButton;
        private Button createProjectButton;
        // 用途：主页“开始游戏”入口按钮复用现有详情区按钮样式，负责进入项目主菜单而不是编辑工作区。
        private Button startGameButton;
        private Button returnToBrowserButton;

        private readonly List<ProjectItemView> projectItemViews = new List<ProjectItemView>();

        private ProjectLoader projectLoader;
        private ProjectDeleter projectDeleter;
        private NewProjectWizard newProjectWizard;
        // 用途：统一复用现有场景运行时执行器，避免主页开始游戏再额外维护一套独立播放入口。
        private SceneRuntimeExecutor sceneRuntimeExecutor;
        // 用途：复用运行时播放器上的固定 UGUI 节点来承接项目主菜单界面。
        private SceneRuntimePlayerPanel runtimePlayerPanel;
        // 用途：统一管理“读取游戏”所依赖的项目级 latest_save.json 读写，避免主页入口直接操作文件。
        private readonly RuntimeSaveService runtimeSaveService = new RuntimeSaveService();
        private ToolsConfig toolsConfig;
        private ProjectEntry selectedProjectEntry;

        private IEnumerator Start()
        {
            InitializeDependencies();
            CacheUiReferences();
            PrepareRuntimeUiState();
            RefreshProjectList();

            yield return null;

            if (autoRunIntegrationTestOnStart)
            {
                Debug.Log("ProjectListPanel integration test started.", this);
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
        }

        private void InitializeDependencies()
        {
            projectLoader = GetComponent<ProjectLoader>() ?? gameObject.AddComponent<ProjectLoader>();
            projectDeleter = GetComponent<ProjectDeleter>() ?? gameObject.AddComponent<ProjectDeleter>();
            newProjectWizard = GetComponent<NewProjectWizard>() ?? gameObject.AddComponent<NewProjectWizard>();
            runtimePlayerPanel = GetComponent<SceneRuntimePlayerPanel>() ?? gameObject.AddComponent<SceneRuntimePlayerPanel>();
            sceneRuntimeExecutor = GetComponent<SceneRuntimeExecutor>() ?? gameObject.AddComponent<SceneRuntimeExecutor>();

            projectLoader.ProjectLoaded -= HandleProjectLoaded;
            projectLoader.ProjectLoaded += HandleProjectLoaded;
            projectLoader.ProjectCleared -= HandleProjectCleared;
            projectLoader.ProjectCleared += HandleProjectCleared;

            newProjectWizard.Initialize();
            projectDeleter.Initialize();
        }

        private void CacheUiReferences()
        {
            browserRoot = RequireChild<RectTransform>("ProjectBrowserRoot");
            workspaceRoot = RequireChild<RectTransform>("WorkspaceRoot");
            modalLayer = RequireChild<RectTransform>("ProjectModalLayer");
            projectListContent = RequireChild<RectTransform>("ProjectBrowserRoot/ContentRoot/ProjectListSection/ProjectListScrollView/Viewport/Content");
            projectListItemTemplate = RequireChild<Button>("ProjectBrowserRoot/ContentRoot/ProjectListSection/ProjectListScrollView/Viewport/Content/ProjectListItemTemplate");
            selectedProjectTitleText = RequireChild<Text>("ProjectBrowserRoot/ContentRoot/ProjectDetailSection/SelectedProjectTitleText");
            selectedProjectDetailText = RequireChild<Text>("ProjectBrowserRoot/ContentRoot/ProjectDetailSection/SelectedProjectDetailText");
            statusText = RequireChild<Text>("ProjectBrowserRoot/ContentRoot/ProjectDetailSection/StatusText");
            workspaceInfoText = RequireChild<Text>("WorkspaceRoot/WorkspaceInfoText");

            createProjectButton = RequireChild<Button>("ProjectBrowserRoot/ContentRoot/ProjectDetailSection/ActionButtonsRoot/NewProjectButton");
            openProjectButton = RequireChild<Button>("ProjectBrowserRoot/ContentRoot/ProjectDetailSection/ActionButtonsRoot/OpenProjectButton");
            deleteProjectButton = RequireChild<Button>("ProjectBrowserRoot/ContentRoot/ProjectDetailSection/ActionButtonsRoot/DeleteProjectButton");
            refreshProjectButton = RequireChild<Button>("ProjectBrowserRoot/ContentRoot/ProjectDetailSection/ActionButtonsRoot/RefreshProjectButton");
            returnToBrowserButton = RequireChild<Button>("WorkspaceRoot/ReturnToBrowserButton");
            EnsureStartGameButton();

            // 绑定场景内固定按钮，后续不再通过代码生成新的基础 UI。
            createProjectButton.onClick.RemoveAllListeners();
            createProjectButton.onClick.AddListener(ShowNewProjectWizard);

            openProjectButton.onClick.RemoveAllListeners();
            openProjectButton.onClick.AddListener(OpenSelectedProject);

            startGameButton.onClick.RemoveAllListeners();
            startGameButton.onClick.AddListener(OpenSelectedProjectStartMenuWithSaveSupport);

            deleteProjectButton.onClick.RemoveAllListeners();
            deleteProjectButton.onClick.AddListener(DeleteSelectedProject);

            refreshProjectButton.onClick.RemoveAllListeners();
            refreshProjectButton.onClick.AddListener(RefreshProjectList);

            returnToBrowserButton.onClick.RemoveAllListeners();
            returnToBrowserButton.onClick.AddListener(ReturnToBrowser);
        }

        private void PrepareRuntimeUiState()
        {
            browserRoot.gameObject.SetActive(true);
            workspaceRoot.gameObject.SetActive(false);
            modalLayer.gameObject.SetActive(true);
            projectListItemTemplate.gameObject.SetActive(false);
            UpdateActionButtons();
        }

        /// <summary>
        /// 用途：在项目浏览器操作区补充“开始游戏”入口，复用现有固定按钮样式，避免新增一套主页按钮模板。
        /// 约束：这里只克隆现有按钮节点，不动态拼装新的基础面板结构。
        /// 影响：创作者可在主页直接进入项目开始菜单，而不必先手动进入编辑工作区。
        /// </summary>
        private void EnsureStartGameButton()
        {
            if (startGameButton != null || openProjectButton == null)
            {
                return;
            }

            startGameButton = Instantiate(openProjectButton, openProjectButton.transform.parent);
            startGameButton.gameObject.name = "StartGameButton";
            startGameButton.transform.SetSiblingIndex(openProjectButton.transform.GetSiblingIndex() + 1);
            startGameButton.gameObject.SetActive(true);

            Text label = startGameButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "开始游戏";
            }
        }

        /// <summary>
        /// 用途：为主页“开始游戏”入口提供带自动存档与读取游戏支持的新主菜单入口。
        /// 约束：继续复用现有固定 UGUI 节点，不新增主菜单基础结构。
        /// </summary>
        private void OpenSelectedProjectStartMenuWithSaveSupport()
        {
            if (!TryLoadSelectedProjectForStartMenu(out ProjectConfig loadedProjectConfig, out string errorMessage))
            {
                ShowStatus(errorMessage, true);
                return;
            }

            runtimePlayerPanel.ShowProjectStartMenu(
                loadedProjectConfig,
                LaunchCurrentProjectGameWithSaveSupport,
                ContinueFromLatestSave,
                null,
                () => ShowStatus("已关闭开始菜单。"),
                RuntimeExitDestination.BrowserHome);
            ShowStatus($"已进入开始菜单：{loadedProjectConfig.projectName}");
        }

        /// <summary>
        /// 用途：从新主菜单进入当前项目的首个场景，并在进入顶层场景前写入 latest_save.json。
        /// 影响：若项目没有可用场景，会在主菜单内直接给出错误提示，不会把创作者踢回浏览器。
        /// </summary>
        private void LaunchCurrentProjectGameWithSaveSupport()
        {
            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            if (string.IsNullOrWhiteSpace(projectRootPath))
            {
                ShowStartMenuError("当前没有已加载项目，无法开始游戏。");
                return;
            }

            if (!SceneConfigQuery.TryResolveStartSceneConfig(projectRootPath, out SceneConfig startSceneConfig) || startSceneConfig == null)
            {
                ShowStartMenuError("当前项目还没有可用场景，无法开始游戏。");
                return;
            }

            StartRuntimeGameSession(
                startSceneConfig,
                null,
                null,
                $"已开始游戏：{ProjectLoader.CurrentProjectConfig?.projectName ?? "未命名项目"} / {GetDisplaySceneName(startSceneConfig)}");
        }

        /// <summary>
        /// 用途：读取当前项目最近一次自动存档，并从存档记录的顶层场景入口继续。
        /// 约束：P0 只恢复变量快照与目标场景，不恢复 CallScene 调用栈中的精确中断位置。
        /// </summary>
        private void ContinueFromLatestSave()
        {
            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            ProjectConfig projectConfig = ProjectLoader.CurrentProjectConfig;
            if (string.IsNullOrWhiteSpace(projectRootPath) || projectConfig == null || !projectConfig.IsValid())
            {
                ShowStartMenuError("当前项目配置无效，无法读取自动存档。");
                return;
            }

            if (!runtimeSaveService.TryReadLatestSave(projectRootPath, projectConfig.projectId, out RuntimeGameSaveData saveData,
                    out string errorMessage))
            {
                ShowStartMenuError(errorMessage);
                return;
            }

            string resumeEntrySceneId = saveData.GetResumeEntrySceneId();
            if (!SceneConfigQuery.TryLoadSceneConfigById(projectRootPath, resumeEntrySceneId, out SceneConfig targetSceneConfig)
                || targetSceneConfig == null)
            {
                ShowStartMenuError($"自动存档指向的场景不存在：{resumeEntrySceneId}");
                return;
            }

            StartRuntimeGameSession(
                targetSceneConfig,
                saveData.storyStateSnapshot,
                saveData.checkpointFrames,
                $"已读取游戏：{projectConfig.projectName} / {saveData.GetResumeCurrentSceneName()}");
        }

        /// <summary>
        /// 用途：统一承接主页开始游戏与读取游戏的正式运行时会话启动，减少开始菜单到场景执行链的重复入口代码。
        /// 约束：这里只负责关闭菜单、启动会话和更新状态，不直接解析场景配置来源。
        /// </summary>
        private void StartRuntimeGameSession(
            SceneConfig sceneConfig,
            RuntimeStoryStateSnapshot storyStateSnapshot,
            List<RuntimeSceneCheckpointFrame> checkpointFrames,
            string successMessage)
        {
            string projectRootPath = ProjectLoader.CurrentProjectRootPath;
            if (string.IsNullOrWhiteSpace(projectRootPath) || sceneConfig == null)
            {
                ShowStartMenuError("当前运行时会话缺少有效场景，无法进入游戏。");
                return;
            }

            runtimePlayerPanel?.DismissProjectStartMenuForPlayback();
            sceneRuntimeExecutor.ExecuteScene(
                sceneConfig.Clone(),
                projectRootPath,
                BuildGameSessionOptions(storyStateSnapshot, checkpointFrames, RuntimeExitDestination.BrowserHome));
            ShowStatus(successMessage);
        }

        /// <summary>
        /// 用途：构建正式游玩会话参数，统一开启自动存档并按需注入读档快照。
        /// </summary>
        private static SceneExecutionSessionOptions BuildGameSessionOptions(
            RuntimeStoryStateSnapshot storyStateSnapshot,
            List<RuntimeSceneCheckpointFrame> checkpointFrames = null,
            RuntimeExitDestination exitDestination = RuntimeExitDestination.ProjectWorkspace)
        {
            return new SceneExecutionSessionOptions
            {
                enableAutoSave = true,
                initialStoryStateSnapshot = storyStateSnapshot,
                initialCheckpointFrames = checkpointFrames ?? new List<RuntimeSceneCheckpointFrame>(),
                projectConfig = ProjectLoader.CurrentProjectConfig,
                exitDestination = exitDestination
            };
        }

        /// <summary>
        /// 用途：把主菜单内的错误提示优先显示到运行时播放器状态栏，避免浏览器隐藏时创作者看不到失败原因。
        /// </summary>
        private void ShowStartMenuError(string message)
        {
            runtimePlayerPanel?.ShowStatusMessage(message, true);
            ShowStatus(message, true);
        }

        /// <summary>
        /// 用途：统一执行主页“开始游戏”前的项目加载校验，避免开始菜单入口和浏览器入口各自维护一套项目加载前置判断。
        /// </summary>
        private bool TryLoadSelectedProjectForStartMenu(out ProjectConfig loadedProjectConfig, out string errorMessage)
        {
            loadedProjectConfig = null;
            errorMessage = string.Empty;
            if (selectedProjectEntry == null)
            {
                errorMessage = "请先选择要开始的项目。";
                return false;
            }

            return projectLoader.TryLoadProject(selectedProjectEntry.ProjectRootPath, out loadedProjectConfig, out errorMessage);
        }

        /// <summary>
        /// 用途：统一生成场景展示名，避免状态栏和开始游戏提示在空场景名时直接显示空字符串。
        /// </summary>
        private static string GetDisplaySceneName(SceneConfig sceneConfig)
        {
            if (sceneConfig == null)
            {
                return "未命名场景";
            }

            return string.IsNullOrWhiteSpace(sceneConfig.sceneName)
                ? sceneConfig.sceneId
                : sceneConfig.sceneName.Trim();
        }

        private void ShowNewProjectWizard()
        {
            newProjectWizard.Show(HandleProjectCreated, message => ShowStatus(message, true));
        }

        private void HandleProjectCreated(ProjectCreationResult result)
        {
            RefreshProjectList(result.ProjectRootPath);
            ShowStatus($"项目创建成功: {result.ProjectConfig.projectName}");
        }

        private void OpenSelectedProject()
        {
            if (selectedProjectEntry == null)
            {
                ShowStatus("请先选择要打开的项目。", true);
                return;
            }

            if (!projectLoader.TryLoadProject(selectedProjectEntry.ProjectRootPath, out _, out string errorMessage))
            {
                ShowStatus(errorMessage, true);
            }
        }

        private void DeleteSelectedProject()
        {
            if (selectedProjectEntry == null)
            {
                ShowStatus("请先选择要删除的项目。", true);
                return;
            }

            projectDeleter.Show(
                selectedProjectEntry.ProjectConfig,
                selectedProjectEntry.ProjectRootPath,
                () =>
                {
                    string deletedProjectName = selectedProjectEntry != null ? selectedProjectEntry.ProjectConfig.projectName : "项目";
                    RefreshProjectList();
                    ShowStatus($"项目已删除: {deletedProjectName}");
                },
                errorMessage => ShowStatus(errorMessage, true));
        }

        private void RefreshProjectList()
        {
            RefreshProjectList(null);
        }

        // 每次刷新都会重新读取工具配置中的项目根目录，并尽量恢复上次或指定的选中项目。
        private void RefreshProjectList(string preferredSelectionPath)
        {
            toolsConfig = ToolsConfig.Load();
            string projectsRootPath = toolsConfig.GetProjectsRootPath();
            DirectoryManager.CreateDirectory(projectsRootPath);

            ClearProjectListItems();
            projectItemViews.Clear();

            List<ProjectEntry> entries = LoadProjectEntries(projectsRootPath);
            if (entries.Count == 0)
            {
                SelectProject(null);
                ShowStatus($"当前目录下没有可用项目: {projectsRootPath}");
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                CreateProjectListItem(entries[i]);
            }

            string selectionPath = !string.IsNullOrWhiteSpace(preferredSelectionPath)
                ? preferredSelectionPath
                : toolsConfig.lastOpenedProjectPath;

            ProjectEntry targetEntry = entries.Find(entry => PathsEqual(entry.ProjectRootPath, selectionPath));
            SelectProject(targetEntry ?? entries[0]);
        }

        // 这里只识别目录下结构完整且配置有效的项目，避免半成品目录或测试残留混入正式列表。
        private List<ProjectEntry> LoadProjectEntries(string projectsRootPath)
        {
            List<ProjectEntry> entries = new List<ProjectEntry>();
            string[] directories = DirectoryManager.GetDirectories(projectsRootPath, "*", false);

            for (int i = 0; i < directories.Length; i++)
            {
                string configPath = PathManager.GetProjectJsonPathByRoot(directories[i]);
                if (!FileManager.TryReadJson(configPath, out ProjectConfig projectConfig) || projectConfig == null)
                {
                    continue;
                }

                if (!projectConfig.IsValid())
                {
                    continue;
                }

                entries.Add(new ProjectEntry
                {
                    ProjectRootPath = directories[i],
                    ProjectConfig = projectConfig
                });
            }

            entries.Sort(CompareProjectEntries);
            return entries;
        }

        // 列表项只展示创作者最常用的摘要信息，详细元数据放到右侧详情区，保持列表扫描效率。
        private void CreateProjectListItem(ProjectEntry entry)
        {
            Button itemButton = Instantiate(projectListItemTemplate, projectListContent);
            itemButton.gameObject.name = $"ProjectItem_{entry.ProjectConfig.projectId}";
            itemButton.gameObject.SetActive(true);
            itemButton.onClick.RemoveAllListeners();

            Text labelText = itemButton.GetComponentInChildren<Text>(true);
            if (labelText != null)
            {
                labelText.alignment = TextAnchor.MiddleLeft;
                labelText.fontSize = 18;
                labelText.text =
                    $"{entry.ProjectConfig.projectName}\n作者 {entry.ProjectConfig.authorName}  |  {entry.ProjectConfig.GetDisplayResolution()}";
            }

            Image background = itemButton.GetComponent<Image>();
            if (background != null)
            {
                background.color = new Color(0.16f, 0.2f, 0.28f, 0.96f);
            }

            ProjectItemView itemView = new ProjectItemView
            {
                Button = itemButton,
                Entry = entry
            };

            itemButton.onClick.AddListener(() => SelectProject(itemView.Entry));
            projectItemViews.Add(itemView);
        }

        // 选中项目后同时刷新详情区和列表高亮，避免右侧信息与左侧选中态不同步。
        private void SelectProject(ProjectEntry entry)
        {
            selectedProjectEntry = entry;

            if (entry == null)
            {
                selectedProjectTitleText.text = "未选择项目";
                selectedProjectDetailText.text =
                    $"当前项目根目录:\n{GetCurrentProjectsRootPath()}\n\n" +
                    "请选择左侧项目，或直接创建新项目。";
            }
            else
            {
                selectedProjectTitleText.text = entry.ProjectConfig.projectName;
                selectedProjectDetailText.text =
                    $"项目ID: {entry.ProjectConfig.projectId}\n" +
                    $"作者: {entry.ProjectConfig.authorName}\n" +
                    $"模板: {entry.ProjectConfig.templateId}\n" +
                    $"分辨率: {entry.ProjectConfig.GetDisplayResolution()}\n" +
                    $"创建时间: {entry.ProjectConfig.createdAt}\n" +
                    $"最后打开: {entry.ProjectConfig.lastOpenedAt}\n" +
                    $"目录: {entry.ProjectRootPath}";
            }

            UpdateProjectItemStyles();
            UpdateActionButtons();
        }

        private void UpdateProjectItemStyles()
        {
            for (int i = 0; i < projectItemViews.Count; i++)
            {
                bool isSelected = selectedProjectEntry != null &&
                                  PathsEqual(projectItemViews[i].Entry.ProjectRootPath, selectedProjectEntry.ProjectRootPath);

                Image background = projectItemViews[i].Button.GetComponent<Image>();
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
            bool hasSelection = selectedProjectEntry != null;
            openProjectButton.interactable = hasSelection;
            startGameButton.interactable = hasSelection;
            deleteProjectButton.interactable = hasSelection;
            refreshProjectButton.interactable = true;
            createProjectButton.interactable = true;
        }

        // 打开项目后先切换到工作区占位界面，再回显关键元数据，后续主编辑器可直接复用这块入口。
        private void HandleProjectLoaded(ProjectConfig projectConfig, string projectRootPath)
        {
            browserRoot.gameObject.SetActive(false);
            workspaceRoot.gameObject.SetActive(true);
            workspaceInfoText.text =
                $"项目名称: {projectConfig.projectName}\n" +
                $"项目ID: {projectConfig.projectId}\n" +
                $"作者: {projectConfig.authorName}\n" +
                $"模板: {projectConfig.templateId}\n" +
                $"分辨率: {projectConfig.GetDisplayResolution()}\n" +
                $"项目目录: {projectRootPath}\n\n";
                // + "这里是后续主编辑界面的占位入口。";
            ShowStatus($"项目已打开: {projectConfig.projectName}");
        }

        private void HandleProjectCleared()
        {
            workspaceInfoText.text = "当前尚未打开项目。";
        }

        private void ReturnToBrowser()
        {
            workspaceRoot.gameObject.SetActive(false);
            browserRoot.gameObject.SetActive(true);
            RefreshProjectList(ProjectLoader.CurrentProjectRootPath);
        }

        // 项目浏览器的状态同时写入 UI 与控制台，便于运行时自测和问题回溯时对照操作步骤。
        private void ShowStatus(string message, bool isError = false)
        {
            statusText.color = isError
                ? new Color(0.96f, 0.45f, 0.45f, 1f)
                : new Color(0.95f, 0.81f, 0.41f, 1f);
            statusText.text = $"{DateTime.Now:HH:mm:ss}  {message}";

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
            string originalProjectsRootPath = ToolsConfig.Load().GetProjectsRootPath();
            string customProjectsRootPath = string.Empty;

            try
            {
                IReadOnlyList<ProjectTemplateManifest> templates = newProjectWizard.LoadAvailableTemplates();
                if (templates.Count == 0)
                {
                    ShowStatus("联调测试失败：未找到任何模板。", true);
                    return;
                }

                ProjectTemplateManifest targetTemplate = templates[0];
                string testProjectName = $"联调测试项目_{DateTime.Now:HHmmss}";
                customProjectsRootPath = PathManager.Combine(
                    PathManager.TempRootPath,
                    "IntegrationProjects",
                    $"CustomRoot_{DateTime.Now:yyyyMMdd_HHmmss}");

                if (!newProjectWizard.TryCreateProject(
                        targetTemplate,
                        testProjectName,
                        "自动联调",
                        customProjectsRootPath,
                        out ProjectCreationResult result,
                        out string createError))
                {
                    ShowStatus($"联调测试失败：创建项目失败。{createError}", true);
                    return;
                }

                Debug.Log($"[PASS] 创建项目成功: {result.ProjectRootPath}", this);

                ToolsConfig updatedToolsConfig = ToolsConfig.Load();
                if (!PathsEqual(updatedToolsConfig.GetProjectsRootPath(), customProjectsRootPath))
                {
                    ShowStatus("联调测试失败：自定义项目根目录没有被正确记录。", true);
                    return;
                }

                Debug.Log($"[PASS] 自定义项目目录记录成功: {updatedToolsConfig.GetProjectsRootPath()}", this);

                if (!projectLoader.TryLoadProject(result.ProjectRootPath, out ProjectConfig loadedConfig, out string loadError))
                {
                    ShowStatus($"联调测试失败：打开项目失败。{loadError}", true);
                    return;
                }

                Debug.Log($"[PASS] 打开项目成功: {loadedConfig.projectName}", this);
                projectLoader.ClearLoadedProject();

                if (!projectDeleter.TryDeleteProject(loadedConfig, result.ProjectRootPath, out string deleteError))
                {
                    ShowStatus($"联调测试失败：删除项目失败。{deleteError}", true);
                    return;
                }

                Debug.Log($"[PASS] 删除项目成功: {result.ProjectRootPath}", this);
                workspaceRoot.gameObject.SetActive(false);
                browserRoot.gameObject.SetActive(true);
                RefreshProjectList();
                ShowStatus("联调测试通过：新建 → 打开 → 删除流程已完成。");
            }
            catch (Exception exception)
            {
                ShowStatus($"联调测试异常：{exception.Message}", true);
                Debug.LogException(exception, this);
            }
            finally
            {
                ToolsConfig restoredToolsConfig = ToolsConfig.Load();
                restoredToolsConfig.SetProjectsRootPath(originalProjectsRootPath);
                restoredToolsConfig.Save();

                if (DirectoryManager.Exists(customProjectsRootPath))
                {
                    DirectoryManager.DeleteDirectory(customProjectsRootPath, true);
                }
            }
        }

        private void ClearProjectListItems()
        {
            for (int i = projectListContent.childCount - 1; i >= 0; i--)
            {
                Transform child = projectListContent.GetChild(i);
                if (child == projectListItemTemplate.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }
        }

        private int CompareProjectEntries(ProjectEntry left, ProjectEntry right)
        {
            int leftRecentIndex = toolsConfig.GetRecentIndex(left.ProjectRootPath);
            int rightRecentIndex = toolsConfig.GetRecentIndex(right.ProjectRootPath);

            int recentCompare = leftRecentIndex.CompareTo(rightRecentIndex);
            if (recentCompare != 0)
            {
                return recentCompare;
            }

            return string.Compare(left.ProjectConfig.projectName, right.ProjectConfig.projectName, StringComparison.OrdinalIgnoreCase);
        }

        private bool PathsEqual(string left, string right)
        {
            return string.Equals(
                PathManager.NormalizePath(left),
                PathManager.NormalizePath(right),
                StringComparison.OrdinalIgnoreCase);
        }

        private string GetCurrentProjectsRootPath()
        {
            return toolsConfig != null
                ? toolsConfig.GetProjectsRootPath()
                : PathManager.DefaultProjectsRootPath;
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到项目浏览器节点: {path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"节点缺少组件 {typeof(T).Name}: {path}");
            }

            return component;
        }

        private sealed class ProjectEntry
        {
            public string ProjectRootPath;
            public ProjectConfig ProjectConfig;
        }

        private sealed class ProjectItemView
        {
            public Button Button;
            public ProjectEntry Entry;
        }
    }
}
