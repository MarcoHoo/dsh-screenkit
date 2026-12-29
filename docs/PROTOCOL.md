# ScreenKit 通信协议

适用范围为 DSH 插件后台、设置页面和 Windows 助手。插件包版本来自 `package.json`，通信协议版本和能力来自 [config/protocol.js](../config/protocol.js)，构建时同步到 C#。宿主兼容范围由 `engines.dsh` 单独判断。

## 进程连接

后台用标准输入输出连接每个助手实例。主通道为 UTF-8 NDJSON，一行一个 JSON 对象，换行由序列化器转义。标准输出只承载消息，不把日志或调试文本拼在消息后面。空行、错误 JSON、未知类型和已失效进程的迟到消息应丢弃。

| 方向 | 消息 | 关键字段和行为 |
| --- | --- | --- |
| 后台 → 助手 | `init` | `version`、`protocol`、`capabilities`、`config`、`revision`。连接建立后发送 |
| 助手 → 后台 | `ready` | `version`、`pid`、`protocol`、`capabilities`。该进程只接受一次握手 |
| 后台 → 助手 | `config` | 带修订号的原生配置子集。助手确认就绪、配置发生变化时发送 |
| 后台 → 助手 | `translation-target` | 默认目标语言提示，卡片保留自己的选择 |
| 助手 → 后台 | `suspended`、`recording-state` | 暂停状态或录屏阶段，录屏结束值为 `Finished` |
| 助手 → 后台 | `log` | `level` 和不含选区、译文及密钥的 `message` |
| 后台 → 助手 | `shutdown` | 停止接收新请求，收尾历史写入和录屏文件。输入流关闭也触发退出 |

当前协议号是整数 `2`，能力分别为 `hotkeys`、`selection-policy`、`list-programs`、`translation-patches`、`pin-preview`。旧助手未声明协议或声明 `1` 时，继续使用旧版快照。协议 2 按能力逐项启用。仅缺少程序枚举时仍能手动填写程序名。包版本不同或能力缺失时设置页提示更新完整插件。未知协议会阻止正常业务消息，后台结束助手并停止重启。

`pin-preview` 表示助手支持 `pinPreviewHotkey`，默认值为 `Alt+E`，受 `screenshotEnabled` 控制，空字符串表示取消绑定。支持该能力的助手须在 `hotkey-status.items` 返回全部六个键位。旧助手可返回缺少速览键的完整五项快照，设置页保留原有状态并提示升级。缩略图、历史路径和选中位置都留在原生助手内。

`pinPreviewInfo` 控制速览辅助信息。取值为 `none`（隐藏）、`index`（序号和总数，默认）或 `index-time`（序号、总数及截图时间）。修改该项会更新已打开的速览，不改变选中项。

`pinPreviewCurves` 将按下回缩和展开贴图的两条三次贝塞尔曲线作为一个字符串提交。格式为 `x1,y1,x2,y2|x1,y1,x2,y2`，坐标为 0 到 1 之间的小数，最多六位小数。两段的起点和终点分别固定为 (0,0) 和 (1,1)。默认值为 `0.099,0.768,0.795,0.232|0.315,0,0.088,1`。宿主读取无效值时回退到默认配置。助手收到格式错误的增量更新时保留上一组有效值。修改曲线不关闭当前速览，也不重置选中位置。

`pinPreviewPressMs` 为回缩时长，整数 20–200，默认 40。`pinPreviewExpandMs` 为手动放大时长，整数 50–500，默认 100。单位均为毫秒。`pinPreviewExpandAuto` 默认为 `false`。启用后，按实际放大倍率计算 190–280 毫秒的时长，同时保留手动值。用户调整放大时长时将新数值与 `pinPreviewExpandAuto=false` 一同提交。助手忽略超出范围或类型错误的增量更新。

退出速览、关闭贴图或成功删除贴图时，助手读取同一组消散参数。预设只批量写入外观参数，示例图、慢放倍率和预设名称留在设置页。粒子和截图像素都留在本机，不经过插件通信通道。

| 字段 | 范围或取值 | 默认值 |
| --- | --- | --- |
| `pinDissolveEnabled`、`pinDissolveFollowSystem` | 布尔值，分别控制粒子效果和是否跟随 Windows 动画设置 | 均为 `true` |
| `pinDissolveDurationMs` | 单张时长 200–1500 毫秒 | 600 |
| `pinDissolveSizeTenths` | 5–60，单位为 0.1 个逻辑像素 | 12 |
| `pinDissolveDensity` | 密度 10–100% | 50 |
| `pinDissolveDistance` | 20–300 个逻辑像素 | 300 |
| `pinDissolveWind`、`pinDissolveSwirl`、`pinDissolveFade`、`pinDissolveVariation` | 气流扰动、旋涡强度、淡出速度、大小随机度，均为 0–100% | 80、85、10、60 |
| `pinDissolveDirection` | `smart`、`up`、`down`、`left`、`right`、`outward` | `up` |
| `pinDissolvePattern` | `patches`、`center`、`edges`、`together` | `edges` |
| `pinDissolveTearScale` | 撕裂尺度 25–300%，相对每张图的自动尺度，绕偏移后的中心缩放 | 300 |
| `pinDissolveOffsetX`、`pinDissolveOffsetY` | 撕裂纹理在图像宽、高方向上的偏移，各 −100% 至 100%，正值向右、向下。`together` 忽略尺度和偏移 | 0、0 |
| `pinDissolveStaggerMs` | 首尾图片起始时间差 0–200 毫秒。单张无额外等待 | 0 |

## 翻译

```json
{"type":"translate","id":"example-1","text":"hello","targetLanguage":"zh-CN"}
{"type":"translation-status","id":"example-1","phase":"thinking","target":"zh-CN","targetLabel":"简体中文"}
{"type":"translation-delta","id":"example-1","append":true,"seq":1,"text":"你"}
{"type":"translation-delta","id":"example-1","append":true,"seq":2,"text":"好"}
{"type":"translation-done","id":"example-1","seq":3,"text":"你好","targetLabel":"简体中文"}
```

第一行来自助手。后续行来自后台，模型确定后可以携带 `route`。示例省略可选字段。

- 每次请求使用新的非空 `id`，最长 200 个 UTF-16 代码单元。原文上限 8,000，任务超时 90 秒。模型解析、提示词以及输出都使用同一份配置快照。
- 首次可用输出尽快发送，后续刷新间隔约 30 毫秒。增量从 `seq=1` 开始，`append=true` 表示只追加新片段。重复片段被忽略，发现跳号后停止追加，等待最终全文。旧协议省略追加标志，每条更新替换当前全文。
- `translation-done.text` 给出完整最终译文，可以修正已有内容。增量流缺少最终全文时不会把残缺结果写入历史。`translation-error` 携带 `errorKey` 或 `message`。成功、失败和停止均为终态。
- 助手发送 `cancel` 和原 `id` 后，后台结束请求并丢弃延迟刷新。换语言、重试和关闭卡片时先使旧请求失效。仅当前活动请求可以更新卡片或写入历史。相同编号被复用时，后台还会检查任务对象身份。

## 设置页与后台

两条本机路由使用 GET 读取，POST 接受 JSON，结果不缓存。成功的 GET 附带 `bridge`，包含后台版本、协议、更新提示标志 `update` 和程序枚举标志 `programs`。助手不可用时可能返回 503。`helper-stopped` 表示重试已耗尽，`helper-incompatible` 表示当前协议或能力不适用。

| 路由 | POST 操作 | 对应原生消息 |
| --- | --- | --- |
| `/api/dsh-screenkit.hotkeys` | `retry`、`listen`、`end` | `hotkey-retry`、`hotkey-listen`、`hotkey-end`。状态按 `revision` 校验，重试用 `requestId`，录入结果按 `token` 匹配 |
| `/api/dsh-screenkit.compatibility` | `mode`、`protect`、`set`、`remove`、`resume`、`reset`、`listPrograms` | `selection-policy` 双向消息。GET 对应 `read`。更改策略必须携带当前修订号，程序枚举只返回程序名 |

`hotkey-status.items` 包含快捷键字段、配置值、生效值、状态和冲突信息。`hotkey-captured` 携带 `token` 与 `spec`。兼容策略的响应携带 `state` 或 `programs`。旧修订号、无匹配请求和格式异常的响应不能覆盖新状态。取词模式为 `safe`、`balanced`、`compatible`，应用规则为 `auto`、`manual`、`off`，WPS 组键为 `:wps`。

## 独立子进程

部分 Windows 环境会在标准输入管道开头写入 UTF-8 字节顺序标记（`EF BB BF`）。取词子进程仅在首条请求前允许一次该标记。发送方仍直接写入长度和数据。后续请求及所有响应不允许添加标记，消息大小限制保持不变。

- `--selection-worker` 使用小端 32 位长度加 UTF-8 JSON。请求最大 8 KiB，结果最大 2 MiB。请求包含前台窗口、进程、起止坐标、触发方式和窗格信息。结果由 [SelectionWorkerProtocol](../native/src/Selection/Worker/SelectionWorkerProtocol.cs) 映射为统一状态。普通空选区与超时、进程退出分开处理。
- `--mp4-encoder` 使用共享内存传输帧和采样数据，独立命令通道负责应答。具体布局由 [RecordingEncoder](../native/src/Recording/Encoding/RecordingEncoder.cs) 定义。
- `dev-` 命令只在显式开发模式下处理。生产设置路由不转发任意调试命令。协议变更需要覆盖旧助手、未知协议、部分能力、乱序、重复和迟到消息，见[回归清单](TESTING.md)。
