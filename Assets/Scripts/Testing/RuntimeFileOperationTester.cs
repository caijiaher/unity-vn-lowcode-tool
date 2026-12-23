using System;
using System.Text;
using UnityEngine;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Testing
{
    public sealed class RuntimeFileOperationTester : MonoBehaviour
    {
        // 测试工程名称会直接参与目录拼接，因此保留为可配置字段，便于后续切换不同测试工作区。
        [SerializeField] private string testProjectName = "RuntimeManualProject";

        // 该开关只用于开发阶段快速回归验证，默认建议关闭，避免每次进入工具都自动改写测试目录。
        [SerializeField] private bool runAllTestsOnStart;

        // 日志文本直接显示在运行时界面中，打包为 EXE 后也能让创作者快速确认测试结果。
        private readonly StringBuilder logBuilder = new StringBuilder();

        private Vector2 scrollPosition;
        private TestPaths cachedPaths;

        private void Awake()
        {
            RefreshPaths();
            AppendInfo("文件操作手动测试已准备完成。");
        }

        private void Start()
        {
            // 仅在显式开启时自动运行，避免影响手动测试步骤和真实运行时数据。
            if (!runAllTestsOnStart)
            {
                return;
            }

            RunAllTests();
        }

        private void OnGUI()
        {
            float panelWidth = Mathf.Min(760f, Screen.width - 40f);
            float panelHeight = Mathf.Min(Screen.height - 40f, 760f);

            GUILayout.BeginArea(new Rect(20f, 20f, panelWidth, panelHeight), GUI.skin.box);
            GUILayout.Label("Visual Novel Tool - 文件操作手动测试", GUI.skin.label);
            GUILayout.Space(8f);

            GUILayout.Label($"程序目录: {PathManager.ApplicationRootPath}");
            GUILayout.Label($"工作区目录: {PathManager.WorkspaceRootPath}");
            GUILayout.Label($"当前测试项目目录: {cachedPaths.ProjectRootPath}");
            GUILayout.Space(10f);

            if (GUILayout.Button("运行全部测试", GUILayout.Height(36f)))
            {
                RunAllTests();
            }

            GUILayout.BeginHorizontal();

            if (GUILayout.Button("创建目录", GUILayout.Height(32f)))
            {
                ExecuteTest(TestCreateDirectories);
            }

            if (GUILayout.Button("写入 JSON", GUILayout.Height(32f)))
            {
                ExecuteTest(TestWriteJson);
            }

            if (GUILayout.Button("读取 JSON", GUILayout.Height(32f)))
            {
                ExecuteTest(TestReadJson);
            }

            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();

            if (GUILayout.Button("复制文件", GUILayout.Height(32f)))
            {
                ExecuteTest(TestCopyFile);
            }

            if (GUILayout.Button("删除测试副本", GUILayout.Height(32f)))
            {
                ExecuteTest(TestDeleteFile);
            }

            if (GUILayout.Button("清空测试目录", GUILayout.Height(32f)))
            {
                ExecuteTest(TestClearDirectory);
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(12f);
            scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));
            GUILayout.TextArea(logBuilder.ToString(), GUILayout.ExpandHeight(true));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void RunAllTests()
        {
            ClearLog();
            RefreshPaths();

            try
            {
                TestCreateDirectories();
                TestWriteJson();
                TestReadJson();
                TestCopyFile();
                TestDeleteFile();
                TestClearDirectory();

                AppendPass("全部文件操作测试通过。");
            }
            catch (Exception exception)
            {
                AppendFail($"测试过程中发生异常: {exception}");
            }
        }

        private void ExecuteTest(Action testAction)
        {
            RefreshPaths();

            try
            {
                testAction.Invoke();
            }
            catch (Exception exception)
            {
                AppendFail($"测试失败: {exception.Message}");
                Debug.LogException(exception, this);
            }
        }

        private void TestCreateDirectories()
        {
            DirectoryManager.CreateDirectory(cachedPaths.ProjectRootPath);
            DirectoryManager.CreateDirectory(cachedPaths.ProjectConfigPath);
            DirectoryManager.CreateDirectory(cachedPaths.ProjectAssetsPath);
            DirectoryManager.CreateDirectory(cachedPaths.ClearDirectoryTargetPath);

            AssertCondition(DirectoryManager.Exists(cachedPaths.ProjectRootPath), "项目根目录创建失败。");
            AssertCondition(DirectoryManager.Exists(cachedPaths.ProjectConfigPath), "项目配置目录创建失败。");
            AssertCondition(DirectoryManager.Exists(cachedPaths.ProjectAssetsPath), "项目资源目录创建失败。");
            AssertCondition(DirectoryManager.Exists(cachedPaths.ClearDirectoryTargetPath), "清空测试目录创建失败。");

            AppendPass($"目录创建成功: {cachedPaths.ProjectRootPath}");
        }

        private void TestWriteJson()
        {
            TestCreateDirectories();

            RuntimeTestData testData = new RuntimeTestData
            {
                projectName = testProjectName,
                authorName = "Codex",
                chapterCount = 3,
                lastSavedTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            };

            FileManager.WriteJson(cachedPaths.ProjectJsonPath, testData);
            AssertCondition(FileManager.Exists(cachedPaths.ProjectJsonPath), "JSON 文件写入后不存在。");

            AppendPass($"JSON 写入成功: {cachedPaths.ProjectJsonPath}");
        }

        private void TestReadJson()
        {
            TestWriteJson();

            RuntimeTestData testData = FileManager.ReadJson<RuntimeTestData>(cachedPaths.ProjectJsonPath);
            AssertCondition(testData != null, "JSON 读取结果为空。");
            AssertCondition(testData.projectName == testProjectName, "JSON 读取后的项目名不匹配。");
            AssertCondition(testData.chapterCount == 3, "JSON 读取后的章节数不匹配。");

            AppendPass($"JSON 读取成功: {testData.projectName}, 章节数 {testData.chapterCount}");
        }

        private void TestCopyFile()
        {
            TestWriteJson();

            FileManager.CopyFile(cachedPaths.ProjectJsonPath, cachedPaths.ProjectJsonCopyPath, true);
            AssertCondition(FileManager.Exists(cachedPaths.ProjectJsonCopyPath), "JSON 副本创建失败。");

            string[] files = DirectoryManager.GetFiles(cachedPaths.ProjectConfigPath, "*.json", false);
            AssertCondition(files.Length >= 2, "目录遍历未找到预期的 JSON 文件。");

            AppendPass($"文件复制成功，共检测到 {files.Length} 个 JSON 文件。");
        }

        private void TestDeleteFile()
        {
            TestWriteJson();

            FileManager.CopyFile(cachedPaths.ProjectJsonPath, cachedPaths.DeleteCandidatePath, true);
            AssertCondition(FileManager.Exists(cachedPaths.DeleteCandidatePath), "待删除测试文件创建失败。");

            bool deleted = FileManager.DeleteFile(cachedPaths.DeleteCandidatePath);
            AssertCondition(deleted, "DeleteFile 返回 false。");
            AssertCondition(!FileManager.Exists(cachedPaths.DeleteCandidatePath), "删除后文件仍然存在。");

            AppendPass($"文件删除成功: {cachedPaths.DeleteCandidatePath}");
        }

        private void TestClearDirectory()
        {
            TestCreateDirectories();

            FileManager.WriteJson(
                PathManager.Combine(cachedPaths.ClearDirectoryTargetPath, "clear_test.json"),
                new RuntimeTestData
                {
                    projectName = testProjectName,
                    authorName = "Codex",
                    chapterCount = 1,
                    lastSavedTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                });

            DirectoryManager.CreateDirectory(PathManager.Combine(cachedPaths.ClearDirectoryTargetPath, "Nested"));
            DirectoryManager.ClearDirectory(cachedPaths.ClearDirectoryTargetPath);

            AssertCondition(DirectoryManager.Exists(cachedPaths.ClearDirectoryTargetPath), "清空目录后根目录被误删。");
            AssertCondition(DirectoryManager.GetFiles(cachedPaths.ClearDirectoryTargetPath, "*", true).Length == 0, "清空目录后仍有文件残留。");
            AssertCondition(DirectoryManager.GetDirectories(cachedPaths.ClearDirectoryTargetPath, "*", true).Length == 0, "清空目录后仍有子目录残留。");

            AppendPass($"目录清空成功: {cachedPaths.ClearDirectoryTargetPath}");
        }

        private void RefreshPaths()
        {
            cachedPaths = new TestPaths
            {
                ProjectRootPath = PathManager.GetProjectRootPath(testProjectName),
                ProjectConfigPath = PathManager.GetProjectConfigDirectory(testProjectName),
                ProjectAssetsPath = PathManager.GetProjectAssetsDirectory(testProjectName),
                ProjectJsonPath = PathManager.GetProjectJsonPath(testProjectName),
                ProjectJsonCopyPath = PathManager.GetProjectJsonPath(testProjectName, "project_copy"),
                DeleteCandidatePath = PathManager.GetProjectJsonPath(testProjectName, "project_delete_me"),
                ClearDirectoryTargetPath = PathManager.Combine(PathManager.GetProjectRootPath(testProjectName), "Temp", "ClearTarget")
            };
        }

        private void AssertCondition(bool condition, string message)
        {
            if (condition)
            {
                return;
            }

            throw new InvalidOperationException(message);
        }

        private void ClearLog()
        {
            logBuilder.Clear();
        }

        private void AppendInfo(string message)
        {
            AppendLine("[INFO]", message);
        }

        private void AppendPass(string message)
        {
            AppendLine("[PASS]", message);
        }

        private void AppendFail(string message)
        {
            AppendLine("[FAIL]", message);
        }

        private void AppendLine(string level, string message)
        {
            string line = $"{DateTime.Now:HH:mm:ss} {level} {message}";
            logBuilder.AppendLine(line);
            Debug.Log(line, this);
        }

        [Serializable]
        private sealed class RuntimeTestData
        {
            // 用于验证项目名在 JSON 中的写入和读取是否保持一致。
            public string projectName;

            // 用于验证字符串字段序列化是否正常。
            public string authorName;

            // 用于验证数值字段序列化和反序列化是否正常。
            public int chapterCount;

            // 用于验证时间字符串等常见元数据是否能稳定写入。
            public string lastSavedTime;
        }

        private sealed class TestPaths
        {
            public string ProjectRootPath;
            public string ProjectConfigPath;
            public string ProjectAssetsPath;
            public string ProjectJsonPath;
            public string ProjectJsonCopyPath;
            public string DeleteCandidatePath;
            public string ClearDirectoryTargetPath;
        }
    }
}
