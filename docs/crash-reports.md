# 崩溃日志收集

游戏下次启动并进入首个场景后，后台线程只检查游戏目录的 `output_log.1.txt`。
日志轮换在原生加载器中先完成，因此它对应上次运行；不扫描 `.2`，不另启监控进程。

识别完整的 `Crash!!!` 行、Unity 原生堆栈分隔行和原生 crash handler 提示，普通异常、聊天中的 crash 字样不会触发。
强退、断电或尚未落盘的崩溃可能没有这些标记；连续多次在托管 Mod 启动前崩溃也可能错过报告。

客户端过滤已知凭据字段、Bearer/Basic 凭据、用户目录、游戏目录、IPv4 和 Steam ID，再压缩并上传。
仅上传该文本日志，不采集转储、截图或其他文件。设置 → YxMod设置 → 崩溃日志自动上传，可关闭采集。
超大日志保留开头与末尾，未压缩上限 8 MiB、压缩上传上限 2 MiB。

本地待上传日志位于 `.yxmod-x64/crash-reports/pending/`，上传成功后写回执再删除待上传副本。
失败时不在游戏中循环重试，下次启动再试，每次最多补传 3 份。待上传日志保留 30 天。
以随机安装 ID 和日志内容 SHA-256 去重。新版本会在本次运行日志记录实际 DLL 哈希；
旧日志没有该标记时，后台显示未知版本，不将更新后的 DLL 版本冒充崩溃版本。

## 阿里云服务

- 公开提交：`POST https://download.mc1.top/api/crash/upload`
- 健康检查：`GET https://download.mc1.top/api/crash/health`
- 私有查看：`https://download.mc1.top/crashes/`，nginx HTTP Basic 登录。
- 日志存储：服务器 `/var/lib/yxmod-crash/reports.sqlite3`，压缩日志及索引均存在本机磁盘。
- 单份上限：压缩 2 MiB、展开 8 MiB；总压缩数据上限 512 MiB、最多 50,000 份，满额返回 507。
- nginx 按 IP 限制平均每分钟 6 次、突发 5 次，并设置总请求速率限制。
- `yxmod-crash-cleanup.timer` 每天北京时间 04:15 后 5 分钟内清理接收满 30 天的报告。
- 部署：`python tools/x64/deploy-crash-service.py`，复用现有私有 SSH 配置。
- 登录信息首次生成到 `E:/Server/.private-connections/yxmod-crash-admin.txt`，不进入仓库。

上传不需要客户端 key，也不提供读取和删除能力。公开接口不能证明提交方是正式 Mod；
崩溃标记验证、限流和存储上限用来限制无效输入及滥用。报告默认仅登录管理员可读。

API 接收 `Content-Type: text/plain; charset=utf-8`、`Content-Encoding: gzip`，请求体是压缩的 UTF-8 日志。
头部 `X-YxMod-Client` 是 32 位小写随机十六进制安装 ID；`X-YxMod-SHA256` 是压缩前内容哈希；
`X-YxMod-Log-Time` 是源日志最后修改时间（Unix 秒）。成功响应含 `ok`、`id`、`sha256`，重复提交返回同一报告。

维护时先运行 `nginx -t`；服务通过 Gunicorn 仅监听 `127.0.0.1:18277`。
回退路由可使用 `/etc/nginx/sites-available/yxmod-download.pre-crash`，恢复前核对后续其他服务变更。
