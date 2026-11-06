# 性能诊断工具

`inspect-map.py` 使用 UnityPy 只读统计地图资源，区分场景实例与共享资源。序列化 Renderer 数量不等于同一帧的可见数量或 draw call 数量。

```powershell
python tools/performance/inspect-map.py '地图目录/data' --output artifacts/performance/map-static.json
```

`TraceHotspots` 分析已有 ETL 中的 CPU 采样，可指定进程和采样时间区间（毫秒）：

```powershell
dotnet run --project tools/performance/TraceHotspots -c Release -- trace.etl report.json
dotnet run --project tools/performance/TraceHotspots -c Release -- trace.etl report.json Human 0 8000
```

`physicsStackSamples` 统计调用栈包含 `physx::`、`PhysicsManager::` 或 `PhysicsScene::` 的 CPU 样本，包含子调用且可能因缺失符号漏计，不是物理步墙钟耗时。指定窗口内没有 CPU 样本时工具报错。

`cpu-sampling.wprp` 保留为 CPU 采样配置。一次性游戏探针和测试脚本已清理；历史结论见 `docs/main-thread-optimization.md` 和 `docs/host-network-threading.md`。