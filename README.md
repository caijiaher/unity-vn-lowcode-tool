# Unity Visual Novel Low-Code Tool

基于 Unity 2022.3 LTS（C# / UGUI / JSON）实现的视觉小说低代码开发工具核心源码（2026 届软件工程本科毕业设计）。

> 说明：本仓库仅包含项目自研的 `Assets/Scripts` 核心 C# 源码（58 个脚本，约 1.8 万行）。第三方插件（`DOTween`、`StandaloneFileBrowser`）及 Unity 编译缓存（`Library/`）未纳入本仓库，在 Unity 中导入源码后按需安装对应插件即可编译运行。

## 核心架构

采用 **编辑态（Editor UI）— 数据层（JSON Config）— 运行时（Runtime Player）** 三层解耦设计，将视觉小说制作流程配置化、低代码化：

```text
Assets/Scripts/
├── Core/              # 路径管理、文件/目录 IO、JSON 序列化、运行时状态
├── ProjectSystem/     # 项目创建向导、项目列表、加载与删除
├── SceneSystem/
│   ├── Data/          # 场景配置与多态功能参数模型
│   ├── Execution/     # ISceneFeatureExecutor 策略执行器、协程调度、条件求值、存档与恢复
│   └── UI/            # 场景编辑、拖拽排序、行内参数编辑与运行时播放器面板
├── CharacterSystem/   # 角色配置、表情管理与立绘预览
├── ResourceSystem/    # 资源导入分类、重名编号、引用扫描与冗余清理
└── Testing/           # 运行时文件操作验证脚本
```

## 关键特性

- **策略模式 + 协程调度**：通过 `ISceneFeatureExecutor` 与 `SceneFeatureExecutorManager` 统一调度 9 类场景功能执行器（背景、立绘、对白、BGM、分支选择、场景跳转、子场景调用、存档等），支持同类节点通过 `featureInstanceId` 实现多实例隔离。
- **简易 DSL 条件求值**：通过 `RuntimeConditionEvaluator` 解析整数/布尔状态变量表达式（如 `int.visitCount >= 2`、`flag.isVisited == true`），动态控制分支选项显示与剧情流转。
- **细粒度存档恢复与防误读保护**：通过 `RuntimeSaveData` 与 `RuntimeStoryState` 记录检查点链、子场景挂起恢复点（`pendingCalledSceneId`）及分支待选恢复令牌（`AwaitingSelectionResumeToken`）；读取时校验项目 ID，阻断跨项目存档误读。
- **资源引用扫描与清理**：通过 `ResourceReferenceScanner` 遍历场景与角色 JSON 配置，自动识别未引用冗余资源；导入重名资源时自动追加序号避免覆盖。

## 功能测试覆盖（6 类 21 项）

在 Unity 2022.3 LTS PlayMode 下完成黑盒功能测试与回归验证，全部通过：

| 测试模块 | 用例数 | 覆盖要点 |
| --- | :---: | --- |
| 项目管理 | 2 | 项目创建向导与目录/JSON 初始化、重启列表加载与删除 |
| 场景编辑 | 4 | 场景创建、多类型功能节点编排、对白多实例隔离、拖拽排序与删除 |
| 资源管理 | 3 | 图片/音频自动分类与重名编号、格式扩展名过滤、未引用冗余资源扫描 |
| 运行时预览 | 4 | 全流程交互与 Esc 恢复、鼠标/空格/回车推进、打字机平滑显示、BGM 异步加载 |
| 存档与读取 | 4 | 基础断点续跑、跨项目存档 ID 拦截防误读、子场景调用恢复、分支待选态恢复 |
| 条件表达式 | 4 | 整数/布尔条件求值、循环访问计数自增、异常表达式容错处理 |

## 依赖说明

- **Unity 版本**：Unity 2022.3 LTS
- **外部依赖（需自行导入）**：
  - [DOTween](https://dotween.demigiant.com/)（用于 UI 过渡动效）
  - [StandaloneFileBrowser](https://github.com/gkngkc/UnityStandaloneFileBrowser)（用于桌面端文件选择对话框）

## License

MIT License
