# 主线程与渲染诊断

默认地图为《云漫蓝海时》`3575850864`，`EngineDiagnosis` 支持通过 `-MapId` 选择其他已安装地图。需要已登录的 Steam、64 位游戏和本机 Roslyn 编译器。脚本不创建或加入多人房间。通用优化结果见 `docs/main-thread-optimization.md`。

默认使用 Unity `-batchmode` 无窗口运行，不接受鼠标键盘输入；探针每帧释放鼠标，保持相机启用并手动绘制到 RenderTexture。只有用户明确允许交互式游戏测试时才添加 `-Interactive`。`Start-Process -WindowStyle Hidden` 单独作用于 Steam，不能防止其启动的游戏抢焦点。无窗口数据记录为 `-camera-enabled-headless`，不与正常窗口 FPS 混用；采样没有实际相机绘制时直接失败。`-AutoCamera` 是保留的负面对照：本版 Player 不会自动绘制相机，其结果会被绘制帧数校验拒绝。

`inspect-map.py` 使用 UnityPy 只读统计地图资源，区分场景实例与共享资源。序列化 Renderer 数量不等于同一帧的可见数量或 draw call 数量。

```powershell
python tools/performance/inspect-map.py '地图目录/data' --output artifacts/performance/map-static.json
```

`test-dense-map.ps1` 临时替换游戏目录中的 Mod 入口，启动 Steam 单人测试，结束后核对 SHA-256 并恢复原 DLL。存在运行中的游戏或未恢复的测试备份时拒绝开始。输出位于 `artifacts/performance/`，后续测试会还原启动时的分辨率、全屏及帧率设置。

```powershell
# 原游戏逻辑与默认渲染；使用 1280×720、关闭垂直同步和帧率上限。
pwsh -NoProfile -File tools/performance/test-dense-map.ps1

# 引擎模式对照。mt 是普通主线程加渲染线程，jobs 是图形任务模式。
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -RenderMode mt
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -RenderMode jobs

# 保持模拟运行，对比原分辨率、低分辨率、关闭相机和恢复。
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis

# 原生引擎实验：仅在进程内修改，测试后恢复，不改磁盘上的引擎 DLL。
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis -NativeCopies
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis -NativeJobs
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis -NativeCopies -MapId 1880991247

# WPR 仅在没有其他录制时开始，采集预热期约 8 秒 CPU 轨迹。
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis -CaptureCpuTrace
dotnet run --project tools/performance/TraceHotspots -c Release -- trace.etl report.json

# 多人采样可明确选择 ETL 起点之后的时间区间（毫秒），避免分析加载阶段。
dotnet run --project tools/performance/TraceHotspots -c Release -- trace.etl report.json Human 0 8000

# 默认推荐的通用优化对照，临时替换启动组件后恢复原文件。
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis -TunedBootstrap -OriginalScheduler -ProductDll YxModDll/bin/Release/YxModDll-x64.dll
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis -TunedBootstrap -NativeProduct -ProductDll YxModDll/bin/Release/YxModDll-x64.dll

# 已部署默认功能的独立检查，不在测试中开启优化开关。
pwsh -NoProfile -File tools/performance/test-dense-map.ps1 -WithMod -EngineDiagnosis -NativeDefaults
python tools/performance/summarize-main-thread.py --require-deployed
```

`mainCores` 是主线程 CPU 时间除以墙钟时间；`processCores` 是整个进程的对应值，单位为等效逻辑核。例如 `mainCores=0.94` 表示主线程使用约一个逻辑核的 94%，不是整颗 CPU 的 94%。GPU 时长未在此工具中采集。

`TraceHotspots` 的 `physicsStackSamples` 统计调用栈包含 `physx::`、`PhysicsManager::` 或 `PhysicsScene::` 的 CPU 样本。它包含这些函数的子调用，缺失符号会漏计；不是物理步墙钟耗时，也不能与托管 `Human.FixedUpdate` 计时相加。指定窗口内没有 CPU 样本时工具报错，不生成空白的成功报告。

`EngineDiagnosis` 保持原画面和物理模拟：预热 30 秒后分别采样 1280×720、640×360、禁用现有相机、恢复相机。关闭相机会同时消除部分主线程渲染准备、原生图形提交及 GPU 工作，因此该对照只能定位渲染链路的整体影响，不能单独证明提交队列积压或确定哪一个原生函数最慢。`SAMPLERS count=0` 表示该 Player 没有开放 Unity 内部采样点，不能将缺失数据解释为开销为零。

指定启动线程配置时，预热后只做两段 8 秒同视角采样，不重复关闭相机。其他地图首次保存精确相机位置和旋转，后续运行复用相同文件。`TunedBootstrap` 测试正式启动默认值；`OriginalScheduler` 临时通过正式配置开关恢复原队列，结束后还原整个配置文件。`NativeProduct` 检查受保护 Mod 的实际回调、后台校验、按需工作线程和跨图回收。`NativeDefaults` 验证部署后的默认状态。`*-exit.json` 记录是否自然退出；完成测试后发生强制终止或非零退出会令脚本失败。

WPR 使用 `cpu-sampling.wprp`，只收集 CPU 采样栈及模块信息，避免初始默认 CPU 配置中大量上下文切换栈对短任务调度的干扰。`NativeJobs` 与 `NativeWake` 是未采用的探索对照，没有加入正式功能。

通用功能入口为“渲染调度优化（重启生效）”和“多线程渲染数据准备”，默认开启。地图专用植被实验、设置及测试分支已删除，地图 ID 仅用于选择测试样本。通用原生复制不缓存地图对象数据。其他 CPU/GPU、多人大规模场景及完整通关路线尚未验证。

主机联机线程验证使用 `test-host-network.ps1`，同样强制无窗口。它创建两轮 Steam 私密房间，检查原版编码一致性、后台收包与主线程 ACK、队列背压、退出回收，并在实际地图中为 8 个模拟客户端编码快照。模拟发送在探针中截获，不向虚构 ID 发包。结果和真实原版客户端验收的区别见 `docs/host-network-threading.md`；测试不会邀请玩家或加入他人房间。
