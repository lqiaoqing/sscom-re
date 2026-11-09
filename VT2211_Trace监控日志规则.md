# VT2211 Trace 监控日志规则

**v2.0（2026-11-09）**：基于一份真实设备 Main Trace 补证，从「源码静态分析 + 工具侧推荐规则」升级为「实采可验证规则」。
对照需求见 [`2211-trace-rule-requirements.md`](2211-trace-rule-requirements.md)；现有实现见 `SscomRe/MainTraceParser.cs`、`MainTraceWindow.cs`。

---

## 0. 本次修订摘要

| 上一版缺口 | 实采给出的答案 | 结论 |
|---|---|---|
| D1 原始日志样本缺失 | 补入 2026-11-09 实采日志，主机接收 `15:06:07.529`–`15:18:07+`，约 12 分钟，含 3 次以上完整「唤醒 → 采集 → 上报 → 关断」循环、多次 Bootloader/复位、两次完整上报 | 🟢 已补（见 §10 关于原件形态的说明） |
| D2 帧边界未定 | `MEM:<n>` 在**所有**快照行帧尾出现，无一例外；快照整行输出，未见 2310 的 200 字节软换行 | 🟢 已定 |
| D3 逐字段表 | 头部 / MOD / MQTT / QHTTP / SIG / GPS / f_spd / BAT 与 2310 同构；BAT 为 4 项（无容量、温度）；新增 5 个小写段 | 🟢 已补入 §3 |
| D4 事件分类 | 实采事件清单 + 现有界面分类见 §5 | 🟡 按「不新增界面功能」收敛 |
| D5 链路关联键 | `t == time` 且 `sync_to_server:1`，两次上报均唯一匹配；publish payload 含完整 JSON，可按 `t` 精确关联 | 🟢 已定，与现有 v1.8.1 实现一致 |
| D6 告警字典 | 按用户口径收敛：不新增告警项，无来源的项不显示 | 🟢 范围已缩掉，不再是阻塞项 |
| 解析模型不兼容 | 实采证实「方案 A」成立：除 5 个小写段和 `door` 语义外，现有解析器可直接复用 | 🟢 改动面收敛到 §8 |

**结论：现在够用了。** 2026-11-09 已按本规则完成解析适配（改动见 §8）：自检 **580/580**、离线回放 14/14 快照与 2/2 上报通过、面板 1125×930 渲染无遮挡。§10 列出仍需设备侧确认的少数项，均不影响首版落地。

---

## 1. 范围、证据与实现口径

### 1.1 证据等级

本文所有条目按三级标注，不得混用：

- **【实采】** —— 2026-11-09 日志中直接出现，附主机时间戳或原文。
- **【源码】** —— 来自固件静态分析，本轮未观测到输出，仅作保留原文的兜底，不写成判据。
- **【未观测】** —— 界面已有该项但 2211 日志里没有，显示 `—` 或留空，**不推断、不报警、不补造**。

源码位置（保留供溯源）：`USER/Tracker/TrackerBehavior.c:731`、`HAL/HAL_Modem.c:4326`、`HAL/HAL_GPS.c:990`、`HAL/HAL_Ble.c:911`、`USER/COMM/TrackerMqtt.c:1650`、`USER/COMM/TrackerReport.c:145`、`USER/Tracker/trackerSystem.c:1135`。
设备标识【实采】：型号 `VT2211`、固件 `1.62.45`、Bootloader `4.0.15`、`48MHz`、IMEI `867295072409236`、模组 `BG95`、topic 前缀 `VT2211/<IMEI>/`。
**需求文档 §6 的 D7 示例写 `VS2211`，实采是 `VT2211`；以实采为准**，否则型号精确匹配会整盘失效。

### 1.2 实现口径（用户 2026-11-09 明确要求，硬约束）

1. **大部分逻辑沿用 VS2310**，按方案 A 处理：只做差异适配，不重写解析器、不做命名段通用解析。
2. **不新增当前界面没有的功能**。不新增卡片、列、弹层、统计项、告警项；`inpl`（在位传感器）、`BLE hold request`、`BLE door close alarm`、`sensor.container` 等 2211 特有数据，界面无对应位置，一律不展示。
3. **日志里有的才显示上去**。界面已有的项，2211 无来源时显示 `—` / `未观测`，不得用 0、缓存值、历史值或推断值填充。
4. 保守口径沿用 v1.8.1：`未观测 ≠ 正常/失败/成功`；`待确认 ≠ 失败`；缓存/快照值标注来源与接收时间。

### 1.3 证据边界

- 本轮为**一份**实采样本，未做固件编译、硬件电流/射频验证。单一版本、单一构建配置。
- 截图只提供展示需求，不代表设备已输出全部枚举。策略缓存与状态快照不证明射频实际扫描或传感器收到广播。
- 2211 是**单 BLE**【实采】：只有小写 `ble:[V14023,...]`，报文 `"ble":{"ver":"14023"}`；需求里的 MCU BLE / SoC BLE 双卡片不得照搬为两个独立扫描器。
- 面板解析完整率是**工具解析完整率**，不是设备健康率或日志零丢失证明。

---

## 2. 输入、消息边界与通用约定（D2，实采定值）

### 2.1 消息边界

| 问题 | 2310 答案 | 2211 实采答案 |
|---|---|---|
| 一行怎么开始 | `#HH:MM:SS ` 或固定前缀词 | 🟢 同。`#HH:MM:SS <model>:[...]` 起头；事件行为 `.\path\file.c(N) `、`Mainstate `、`System Restarting`、固定词 |
| 一条消息何时结束 | `MEM:` 出现 | 🟢 **同，且已实证恒定**：所有快照行均以 `MEM:<n>` 收尾（实采值 `0 / 64 / 96 / 608 / 1056 / 1088 / 2528 / 6272`）。`MEM:0` 是常态，不得当健康指标或阈值 |
| 软换行 | 约每 200 字节插入，可能断在字段名中间 | 🟡 **本样本未见快照被软换行拆开**，快照整行输出（最长约 280 字节）。仍保留 2310 的片段拼接能力作为兜底，不主动套用 200 字节切分 |
| 串口分包 | 有 | 🟢 有。`[15:06:16.417]收←◆.\..\HAL\HAL_Ble.c(` 断在文件名中间，下一包 `[15:06:16.636]` 续上；按字节重组，不完整行不解析 |
| 多记录粘连 | 有 | 🟢 有且密集。`15:13:21` 之后一个接收包内连续十余条 `#` 快照，每条独占一行。按行首 `#HH:MM:SS` 切分即可，现有 `IsLogicalStart` + `IsSnapshotComplete(MEM:)` 路径可直接复用 |
| 单行长度上限 | 16 KB | 🟢 实采最长为 publish payload 行（约 1.1 KB）与 `encode report ok` 的 JSON 行，`MaxLineChars = 16*1024` 足够 |
| 无换行二进制流 | 判非文本丢弃 | 🟢 沿用现有 `LooksLikeText` + 缓冲上限 |

多行块按结构收尾，不靠超时猜测：`encode report ok(<len>):` 后接一行 JSON；`tracker_system_print_trail_point:` 后接 tab 缩进多行；`mqtt_send ok:` 后接 URC 多行。JSON 需括号配平且解码成功才计完整。

### 2.2 时间与通用约定

1. 每条记录保留**本机接收时间**、设备快照时间、原文、来源、解析状态。接收时间用于时间线与超时。
2. `#HH:MM:SS` 是设备本地时分秒，无日期，不推断 UTC 或跨日顺序。报文 `t`、轨迹点 `time`、`BLE hold request: until=` 是 UTC 秒，保留原始整数。
3. **设备 RTC 确有跳变**【实采】：开头 `Current Time: 15-09-26 11:50:56`（`until=1443268558` = 2015-09-26 11:55:58 UTC），校准后变 `26-11-09 07:12:00`（`until=1794208xxx` = 2026-11-09 UTC）；快照设备时间从 `#03:50:57` 跳到 `#23:06:20`。**禁止用设备时钟计算会话时长或跨重启排序**，一律用本机接收时间。
4. `t` 是 UTC 秒已实证：`t:1794208048` = `2026-11-09 07:07:28 UTC`，与同轨迹块 `report time(UTC): 2026-11-09 07:07:28` 完全一致；`t:1794208393` = `07:13:13 UTC`，同样吻合。
5. 一次面板会话以开始采集为起点；设备重启另建运行段，不清除会话累计。串口断连、日志丢失、Trace 来源改变、时钟回拨时中断跨段推断。
6. 脱敏：`info.pwd`、`info.iccid`、IMEI、MAC、经纬度、服务器/URL/topic、原始下行默认隐藏；复制原文显式提示含敏感数据。实采 JSON 中这些字段均存在。

---

## 3. 与 VS2310 的逐段差异清单（方案 A 的答案，D3）

### 3.1 完全一致、零改动复用

| 段 | 2211 实采形态 | 现有解析器 |
|---|---|---|
| 头部 | `VT2211:[1.62.45,4.0.15,48MHz,BATTERY,SENSOR_ACQ]`（5 项） | 🟢 `ParseSnapshot` 从位置 10 取型号，字段 0–4 直接映射；`VT2211` 不在 `SnapshotSectionLabels` 中，模型校验通过 |
| `MOD` | `MOD:[OFF]` / `MOD:[CLOSING]` / `MOD:[,,INIT,ATOK,0]` / `MOD:[CHINA MOBILE,NBIOT,ACTIVATED,INQ_IP,18]` | 🟢 5 项/3 项/1 项分支已覆盖；空运营商 `,,` 与 `N/A,N/A` 均按原文 |
| `MQTT` | `MQTT:[--]` / `MQTT:[Conn. 0]` / `MQTT:[Pub 0]` / `MQTT:[Close 3]` | 🟢 空格分隔，首空格切分逻辑已覆盖 |
| `QHTTP` | `QHTTP:[-- 0]` / `QHTTP:[Idle 18]` | 🟢 同上 |
| `SIG` | `SIG:00` / `SIG:90` / `SIG:96` | 🟢 标量；注意 `00` 有前导零，按字符串保留，不换算 dBm |
| `GPS` | `GPS:[OFF]` / `[ON,0,0.0,0.00000,0.00000,0km/h,W,IDL,0m]` / `[ON,2,0.9,22.70473,113.81227,0km/h,N,IDL,11m]`（9 项） | 🟢 全一致；`IsLiveFix` 只认状态码 `1/2`，实采 `2` 为定位、`0` 为未定位，判定正确 |
| `f_spd` | `f_spd:[1km/h]` | 🟢 一致 |
| `MEM` | `MEM:0` … `MEM:6272` | 🟢 一致，作整帧完整性标志 |

### 3.2 同名但语义/字段数不同 —— 必须按型号分支

| 段 | 2310 | 2211 实采 | 处理 |
|---|---|---|---|
| `BAT` | 6 项 `[charge,V,mA,%,mAH,°C]` | **4 项** `[0,3.76V,0mA,42%]`，无容量、无温度 | 🟡 前 4 项映射不变；容量/温度界面项显示 `—`。报文 `sta.capacity:0`、`sta.batTemp:0` 是无效/未观测，**不得当有效值填入** |
| `DOOR` | 大写 `[状态, 绑定数]` | **小写** `door:[OPEN,CLOSE]` / `[INV,INV]` / `[CLOSE,CLOSE]`，是**槽位状态数组**，无绑定数 | 🔴 现有 `DoorState=door[0]`、`DoorBound=door[1]` 会把 `CLOSE` 当绑定数。2211 分支：解析为状态数组，`door[0]` 只作第一槽位原文；整体状态优先取报文 `sta.doorStatus`（`0`关/`1`开/`255`无效），并标注「报文时点值」 |
| `TPMS` | 大写 `TPMS:[1]` | **小写** `tpms:[2/2]` / `[0/2]` | 🟡 只取 `reported/bound` 计数部分展示；无 MAC、无轮位，不从顺序推断 |
| `THS` | 大写 `THS:[1]` | **小写** `ths:[0/3]` / `ths:[1/3, 28.1C/65%]` | 🟡 只取计数与有效温湿度；`0.0C/0%` 为占位，不按实测展示 |
| `MCU_BLE` | 大写 `[版本, FORCE/PERIOD]` | **小写** `ble:[V14023,scan,act_force]` / `act_period` / `act_2521` | 🟡 第 1 项 `V14023` 映射到界面「MCU BLE」列，与报文 `ble.ver=14023` 一致；第 2/3 项是**固件缓存动作**，不是 RF 验证，也不映射到「SoC BLE」 |

> 大小写是**实采硬约束**：`Section()` 用 `StringComparison.Ordinal`，大小写敏感。必须做显式别名（`door`/`tpms`/`ths`/`ble`），**不要**把 `Section` 整体改成大小写不敏感，否则未来出现大写 `BLE` 会与小写 `ble` 混淆。

### 3.3 2211 新增、界面无对应 —— 忽略（不新增功能）

| 段/日志 | 实采形态 | 处理 |
|---|---|---|
| `inpl` | `inpl:[0mV,0%,absent,spec:0]` / `[0mV,0%,none,spec:0]` | 不展示。附：`absent` ↔ `none` 在启动/采集阶段反复切换，实采**不支持**把 `none` 判为故障，上一版「none 是 fault 状态」的源码推断作废 |
| `sensor.container` | `containerInPlace:3` | 不展示 |
| `BLE hold request` | `until=..., duration=300.` | 不新增卡面；如已有事件规则匹配则进时间线，否则忽略 |
| `BLE door close alarm` / `BLE stop to scan!` / `Ble start connect AS2521` / `set_sensor_mac ok` / `Sensor TPMS process complete!` | 实采多条 | 同上 |
| 大写 `BLE:[n]` | **本样本未出现**（上一版 §3.1 样例里的 `BLE:[0]` 是构造值） | 保留兜底解析，但界面无独立来源，不显示 |

### 3.4 2310 有、2211 无 —— 显示 `—` / 不显示

`RPD`、`SOC`、`SOC_ERR`、`LDR`、`TH`（板载温湿度）、`MCU_BLE` 的模式值、`SOC_BLE` 全项、`DOOR` 绑定数、`BAT` 容量与温度。
**特别注意**：`SOC_ERR` 与 `DOOR INVALID` 是现有「链路与电源」弹层的统计项，2211 无来源 → 显示 `未观测` 或 0，**不得推断为设备正常或故障次数**。`door:[INV,INV]` 在每次 STARTUP 快照都出现【实采】，是启动未就绪，若按「DOOR INVALID」计数会造成每次唤醒都误报。

---

## 4. 状态快照

### 4.1 识别与完整性

```
#23:06:24 VT2211:[1.62.45,4.0.15,48MHz,BATTERY,SENSOR_ACQ] MOD:[OFF] GPS:[ON,2,0.9,22.70473,113.81227,0km/h,N,IDL,11m] f_spd:[1km/h] BAT:[0,3.76V,0mA,42%] ble:[V14023,scan,act_force] inpl:[0mV,0%,none,spec:0] tpms:[2/2] ths:[1/3, 28.1C/65%] door:[OPEN,CLOSE] MEM:0
```

起始匹配沿用现有 `ParseSnapshot`：行首 `#` + `#HH:MM:SS` 时间格式 + 位置 10 起取型号。完整快照 = 合法头部 + 完整行 + `MEM:` 帧尾 + 合法 `MOD`/`GPS`/`BAT`。
现有 `hasCore >= 3`（mod/mqtt/gps/bat/door）口径对 2211 仍成立：启动段 `MOD+GPS+BAT = 3` 刚好通过，DATA_UL 段为 4；**实采所有快照均不会被判 malformed**。

### 4.2 状态枚举（实采收敛）

| 项 | 实采出现 | 源码保留但未观测 |
|---|---|---|
| 主状态 | `STARTUP`、`BATTERY`、`POWERDOWN` | `WORKING`、`LONG_STANDBY`、`POWERSAVE`、`LOW_PWR`、`UPDATING`、`TESTMODE`、`SENSORTEST`、`STORAGEMODE` |
| 子状态 | `IDLE`、`GPS_ACQ`、`SENSOR_ACQ`、`PACKAGE`、`DATA_UL` | `VIB_DET`、`HEARTBEAT` |
| MOD 状态 | `OFF`、`INIT`、`ACTIVATED`、`CLOSING` | `POWERSAVE`、`UNKNOWN` |
| MOD 步骤 | `ATOK ATE0 CGMM CGSN CPIN ICCID QCFG_QUERY CSQ CGREG CEREG_2 CEREG CGATT QNWINFO QLTS INQ_IP` | 未知步骤按原文 |
| MQTT | `-- Init Open Conn Sub Conn. Pub Idle Close` | `Disc` |
| QHTTP | `-- Idle` | `Save Post Download` |
| GPS 状态码 | `0`（未定位）、`2`（定位） | 其他按原值，不推断含义 |
| 门状态 | `OPEN CLOSE INV` | `INV` 为启动未就绪，不是开/关，也不是故障 |

`Conn` 为连接过程、`Conn.` 为已连接状态，须区分。`ACTIVATED` 不等于服务端可用【实采：`ACTIVATED` 后还经历 `QMTOPEN/QMTCONN/QMTSUB` 才发布】。
状态切换沿用现有双来源标注：`Mainstate <state> Entered Event:<event>` 为固件直接事件（实采 `POWERDOWN`、`BATTERY`），相邻有效快照值变化为「快照推断」；重启、断连、缺快照后不补造中间状态。

### 4.3 定位、电池、报文单位

- GPS 9 项与 `f_spd` 同 2310；坐标显示最近有效观察时同时显示来源、接收时刻与「样本新鲜度未确认」。
- **HDOP 单位差异已实证**：快照 `GPS:[...,0.9,...]` / 轨迹块 `hdop:1.0`，报文 `gps.hdop:9.600000` / `9.700000` 为源码 ×10 值，显示前 ÷10（得 0.96 / 0.97），与快照同量级。两处来源分别标注，不混用。
- BAT 充电状态以 `BAT[0]` 标志为准，不以电流符号推断。
- 报文 `sensor.thSensor[][3]`：`281` → 28.1°C，与快照 `ths:[1/3, 28.1C/65%]` 一致；`8880` 是无效温度标记【实采两条】，显示「无效」而非 888°C。
- `sensor.bleTpms[]` 实采两条均为 `["...",4,0,0,4,0]`（全 0 无效样本），但快照 `tpms:[2/2]` 显示 2/2 绑定 → **不得仅凭数组存在或绑定计数认定传感器在线/有效**，按 MAC 原值展示明细并标注无效。
- `sta.doorStatus:1` 与快照 `door:[OPEN,CLOSE]` 一致，印证「任一门开即开」聚合；`sensor.bleDoor[]` 状态 `0`关/`1`开/`255`无效。

---

## 5. 事件行清单（D4，按现有界面分类收敛）

分类沿用现有八类：`状态 / 上报 / 传感器 / 拍照 / 异常 / 网络 / 下发 / 本机`。**只列现有时间线能承载的项；无对应界面的不新增。**

| 原文匹配（实采） | 分类 | 是否告警 | 现有界面落点 |
|---|---|---|---|
| `System Restarting from "Standby Wakeup"...` / `"Normal Reset"...` | 状态 | 是 | 运行段分界 / 时间线 |
| `Mainstate <S> Entered Event:<E>` | 状态 | 否 | 时间线（固件直接事件） |
| `enter powersave state!` / `wakeup adjusted by BLE hold_scan: remaining=..s, wakeup=..s, original=..s.` / `this wakeup lasted <s>s, next wakeup at HH:MM:SS(+HH:MM:SS),(...) PA0 Wakeup disabled` | 状态 | 否 | hero 最近唤醒 / 计划下次唤醒、链路与电源弹层 |
| `BLE policy update: mode=<period\|force>, charging=<n>, moving=<n>, mandatory=<n>, hold=<n>, remain:<n>, scan=[<i>,<d>]` | 传感器 | 否 | 时间线（参数变化时输出，实采 `remain` 有 `0/60/231/235/300`；不证明配置写入或射频成功） |
| `BLE sensor connect required, aborting current scan.` / `Ble start connect AS2521, MAC:...` / `ble:[Vn,scan,act_force\|act_period\|act_2521]` | 传感器 | 否 | 时间线诊断视图 |
| `Sensor AS2521 connection timeout!` | 异常 | 是 | 最近异常条 / 时间线（实采两次：`15:07:27`、`15:13:11`；仅该次连接超时，不推广为永久故障） |
| `tracker modem open` / `TM_Init_Enter` / `TM_Closing_Enter` / `TM_Off_Enter` / `hal modem close by powerkey` | 网络 | 否 | 链路详情（沿用现有 Modem 观察） |
| `mqtt task started` / `mqtt_client_open ok ...` / `mqtt client 0 connect ok result=0 retcode=0` / `mqtt client 0 subscribe "..." ok` / `mqtt_client_close ok ...` | 网络 | 否 | 链路详情 / 会话摘要 MQTT 观察 |
| `encode report ok(<len>):` + JSON | 上报 | 否 | 报文记录「已编码」 |
| `mqtt_send cmd:at+qmtpub=...,"VT2211/<IMEI>/report",<len>` | 上报 | 否 | 报文记录（携带长度，与 encode `<len>` 一致：927 / 928） |
| `mqtt client 0 publish "<topic>" "<payload>" ok, msg_id=0, result=0` | 上报 | 否 | 报文记录「已发布」 |
| `gps payload pubilsh success`（拼写按源码保留） | 上报 | 否 | 与同一 report 的 publish ok **不重复计数** |
| `tracker_system_print_trail_point:` + `time:<n>` / `sync_to_server:<0\|1>` | 上报 | 否 | 存点匹配、上报间隔 |
| `qhttp post OK:` / `qhttp post err:` / `Http Get ok/failed` | 网络 | 视规则 | **本样本未观测** QHTTP 实际操作，仅快照 `QHTTP:[Idle n]` |

**纠错**：上一版 §6.1 把 `tracker_mqtt_send_gps_report_ext ret=...` 列入失败日志表。实采 `ret=0` 出现在**成功**路径（`15:08:02.690`、`15:13:45`），应改列为「上报提交结果」，按 `ret` 原值显示，`ret=0` 不计失败。
**未观测**：`report content failed:`、publish `failed`、`connect retrying`、`connect failed`、`receive new cfg/cmd/upgrade`、`SOC_ERR` 稳定协议 —— 本样本均无，保留兜底规则，不构造判据。

---

## 6. 上报链路与统计（D5，实采已定）

### 6.1 实采两次完整链路

| 阶段 | 第一次（主机时间） | 第二次 |
|---|---|---|
| 本地存点 `sync_to_server:0` | `15:07:30.487`，`time:1794208048` | `15:13:15.004`，`time:1794208393` |
| 编码 | `15:08:02.690`，`encode report ok(927):` JSON `"t":1794208048` | `15:13:45`，`encode report ok(928):` `"t":1794208393` |
| 提交 | `at+qmtpub=...,"VT2211/867295072409236/report",927` | `...,928` |
| 发布成功 | `15:08:02.965`，`publish ... ok, msg_id=0, result=0`，payload 含完整 JSON | 同 |
| 同步存点 `sync_to_server:1` | `15:08:03.343`，`time:1794208048` | `15:13:45` 后，`time:1794208393` |
| 固件成功提示 | `15:08:03`，`gps payload pubilsh success` | 同 |

**关联键（唯一）**：`报文 JSON 顶层 t` == `轨迹块 time` == `publish payload 中的 t`，且存在 `sync_to_server:1`。
这与现有 v1.8.1 实现（存点 `time` 与报文 `t` 精确匹配）**完全一致，无需改统计口径**。publish payload 含完整 JSON，因此可用 payload 精确关联，不必退化为就近时间。两次 `t` 分别为 1794208048 / 1794208393，本会话内互不重复。

保留原有保护：同秒重复 `t`、历史补发、缓存覆盖、断连、重启、交错输出时保留多候选并标歧义，不强制一对一；对无唯一匹配的成功事件只统计「观察到发布成功」，不计「轨迹匹配成功」。

### 6.2 统计口径（沿用现有，不改）

- 编码数 = 观察到的编码事件数；发布成功数 = 去重后 report 发布成功事件数；匹配成功数 = 唯一匹配到编码及 `sync_to_server:1` 的数量。
- 成功率 = `唯一匹配成功的编码数 / 编码数`，分母 0 显示 `—`，标注「本会话观察匹配率」，不是服务端接收率。
- 上报间隔按唯一匹配成功的**不同轨迹点** UTC `time` 排序取相邻差。本样本 2 点 → 样本数 1，平均/最大 = **345 秒**（1794208393 − 1794208048）。少于 2 点显示 `—`。
- `encode report ok(927)` 的 `<len>` 是 `strlen` 字节长度，与 `at+qmtpub` 尾数一致；长度不符或 JSON 截断只增加解析失败/不完整数，不计固件组包失败。
- 待确认 ≠ 失败；失败日志数与唯一失败报文数分开统计，无法唯一关联时只展示失败日志数。
- 时间线每条保留「直接设备日志 / 快照推断 / 工具计算」来源；通用 `error` 字符串只作原文检索，不自动认定异常。

---

## 7. 现有界面字段映射与裁剪（用户约束落地）

**原则：界面结构一列不改，只映射数据源；无来源填 `—`/`未观测`。**

| 面板项 | 2310 来源 | 2211 来源 | 处理 |
|---|---|---|---|
| 设备型号 | 头部模型 | `VT2211` | 🟢 直接显示 |
| MCU 固件 / Bootloader | 头部 [0]/[1] | `1.62.45` / `4.0.15` | 🟢 |
| SoC 固件 | `SOC:[...]` | 无 | ⚪ `—` |
| MCU BLE | `MCU_BLE:[v,mode]` | `ble:[V14023,...]` 第 1 项 | 🟢 显示 `V14023`，详情注明单 BLE |
| SoC BLE | `SOC_BLE:[v,mode]` | 无 | ⚪ `—`，不推断第二颗 BLE |
| 本次面板会话 | 工具计算 | 同 | 🟢 |
| 运行总状态 / 完整度圆环 | 头部 [3]/[4]、完整数 | 同 | 🟢 |
| 最近唤醒 / 计划下次唤醒 | 省电计划日志 | 同（实采 3 组） | 🟢 |
| 最近异常条 | 规则匹配 | `Sensor AS2521 connection timeout!` 等明确匹配项 | 🟡 只统计明确匹配；`SOC_ERR` 无来源，`door INV` 为启动态，均不计数 |
| 网络与通信卡 / 链路详情 | MOD/MQTT/QHTTP/SIG + MQTT 事件 | 同 | 🟢 |
| 定位 / HDOP / 速度 / 行驶 / 分段 / 最近坐标 | GPS 9 项 + f_spd | 同 | 🟢 |
| 电池 / 电流 / 未充电 | BAT [1][2][0] | 同（BAT 4 项） | 🟢 |
| 容量 / 温度 | BAT [4][5] | 无 | ⚪ 显示 `—`，不填 `sta.capacity:0` |
| 门磁 | `DOOR:[state,bound]` + RPD | 小写 `door:[s1,s2]` | 🟢 快照按槽位聚合（任一 OPEN 即开、全 CLOSE 才关、含 INV 不给结论）；RPD 无来源显示 `—`（标签保留，界面结构不改）；报文 `sta.doorStatus` 按原值进详情并标「报文时点值」 |
| TPMS / THS | `TPMS:[n]` / `THS:[n]` + 报文数组 | 小写 `tpms:[r/b]` / `ths:[r/b, ...]` + 报文数组 | 🟡 显示计数与按 MAC 明细；`8880`、全 0 TPMS 标无效 |
| 报文记录 / 会话摘要 / 业务时间线 | encode→publish→trail | 同（实采 `t==time` 2/2 唯一匹配） | 🟢 成功率 100%（本会话观察）、间隔 345s（n=1） |
| `inpl` / container / BLE hold / door close alarm | — | 实采有 | ⚪ **界面无对应，不新增、不显示** |

---

## 8. 解析器改动点（已实现，2026-11-09）

按 §1.2「不新增界面功能」，实际只改 `MainTraceParser.cs` 与 `SelfTest.cs`；`MainTraceWindow.cs` / `MainTracePopups.cs` / 统计口径均未动：

1. **小写段别名**：新增 `door` / `tpms` / `ths` / `ble` 到 `Section()` 取值的显式别名表（保持 `Ordinal`，不改全局大小写）。`inpl` 不取。
2. **`door` 型号分支**：`VT2211` 时按槽位状态数组解析，不套 `DoorBound=door[1]`；整体门状态优先用报文 `sta.doorStatus` 并标「报文时点值」。`INV` 不计异常。
3. **`tpms` / `ths` 截断**：只取 `r/b` 计数与有效数据项，避免把 `1/3, 28.1C/65%` 整串塞进「绑定」文案。
4. **`ble` → MCU BLE 版本**：取第 1 项 `V14023`；`SoC BLE` 保持空；动作值仅进时间线诊断，不作 RF 结论。
5. **确认项（无需改）**：`IsLogicalStart` 对 `#HH:MM:SS` 逐行切分 + `IsSnapshotComplete` 的 `MEM:` 判据，已覆盖实采的粘连与分包；`hasCore >= 3` 对 2211 全部通过；`MaxLineChars = 16 KB` 足够；`IsLiveFix` 对状态码 `2` 判定正确。
6. **回归用例**：把 §9 样例与实采关键片段加入 `SelfTest.cs`，并用 `--mt-parse` / `--mt-ui` 对回放语料离线核对。
7. **提交阶段适配**（实采回放时发现）：2211 用 `mqtt_send cmd:at+qmtpub=...,"<topic>",<len>`，现有分支只认 2310 的 `mqtt publish enter ok topic=... len=...`，已扩展为两者共用同一分支并回填 `Topic`。
8. **消除假告警**（实采回放时发现）：2211 是周期唤醒设备，`ACTIVATED → CLOSING/OFF` 是正常关断。原来沿用 2310 的 `OFF/CLOSING → Alert` 会让每次唤醒污染「最近异常」条，已按型号关闭；`VS2310` 行为有回归用例保证不变。
9. **事件切分**（实采回放时发现）：2211 的业务行前缀是 `.\path\file.c(N) `，没有 2310 的 `[INFO]` 标记。已在 `ArtifactStartFragments` 补 `tracker_system_print_trail_point` / `encode report ok(` / `mqtt client 0 publish` 等，确保编码、发布、存点三个阶段各自成条；只影响首字符为 `.`/`\`/`\0`/`/` 的行，`[INFO]` 行不受影响。

**实现与验证**

- `_analysis/2211-replay-sample.txt`：从实采日志节选的回归语料，含启动 INV、分包、未定位/已定位快照、传感器超时、两次完整上报、门磁开→关、正常关断与省电计划。
- `--selftest`：`580/580`（新增 21 项 VT2211 用例），Release **0 警告 0 错误**。
- `--mt-parse`：`model=VT2211`、`snapshots=14 malformed=0`、`reports=2 success=2 pending=0 rate=100%`、`doorInvalid=0`、`socErrSnapshots=0`，两条 `topic=VT2211/867295072409236/report`、`outcome=Success`。
- `--mt-ui`：1125×930 面板渲染无遮挡；设备型号 `VT2211`、MCU BLE `V14023`，SoC 固件 / SoC BLE / 容量温度均为 `—`，完整度 14/14。

> 实采文本是**接收窗口文本**，带 `[HH:MM:SS.mmm]收←◆` 主机时间戳前缀，这是工具显示层加的，原始串口字节流不含。`MainTraceHarness.ParseFile` 会剥离该前缀，所以上述语料可直接回放；正式回归仍建议使用工具导出的 TXT/HTML 原始记录。

---

## 9. 实现验收样例

以下均取自本轮实采或按其构造，需覆盖任意串口分片、多记录合并、路径/行号变化。

1. `#23:06:24 VT2211:[...,BATTERY,SENSOR_ACQ] MOD:[OFF] GPS:[ON,2,0.9,22.70473,113.81227,0km/h,N,IDL,11m] f_spd:[1km/h] BAT:[0,3.76V,0mA,42%] ble:[V14023,scan,act_force] inpl:[...] tpms:[2/2] ths:[1/3, 28.1C/65%] door:[OPEN,CLOSE] MEM:0` → 解析 BATTERY/SENSOR_ACQ、MOD OFF、GPS 状态 2、电池 3.76V；容量/温度显示 `—`，SoC 固件/SoC BLE/RPD 显示 `—`。
2. 启动快照 `#03:50:57 VT2211:[...,STARTUP,IDLE] ... door:[INV,INV] MEM:1056` → `INV` 不生成 DOOR INVALID 计数、不触发告警；`MQTT/QHTTP/SIG` 显示本快照未提供。
3. `ble:[V14023,scan,act_force]` + `BLE policy update: mode=force, charging=0, moving=0, mandatory=1, hold=1, remain:235, scan=[5,3]` → 显示单 BLE 的 FORCE 策略与来源；不显示 SoC BLE、不显示 RF 验证成功。
4. `sensor.thSensor=[["7C-D9-F4-13-F6-C9",1,1,281,65],["...",1,0,8880,0],["...",1,0,8880,0]]` → 28.1°C 有效，另两条显示无效；`sensor.bleTpms` 两条全 0 → 不认定在线有效，不从数组顺序推出轮位。
5. `encode report ok(927)` → JSON `"t":1794208048` → `publish ... ok, msg_id=0, result=0` → `time:1794208048 sync_to_server:1` → `gps payload pubilsh success`：编码 1、发布成功 1（publish ok 与 pubilsh success 不重复）、匹配成功 1、成功率 100%。
6. 两个唯一匹配存点 `1794208048`、`1794208393` → 间隔样本 1，平均/最大 345 秒；只有一个点显示 `—`。
7. 分包 `.\..\HAL\HAL_Ble.c(` 与后续片段拼接 → 不产生半条事件；一包内 10+ 条 `#` 快照逐条独立解析，完整率按条计。
8. 设备时间从 `#03:50:57` 跳到 `#23:06:20`、RTC 从 2015 校准到 2026 → 会话时长与排序按本机接收时间，不跨跳变拼接；计划唤醒时刻仅按原文显示，不推算实际唤醒。
9. `tracker_mqtt_send_gps_report_ext ret=0` 出现在成功链路 → 不计失败；`MEM:0` 不触发任何健康判断。

---

## 10. 剩余风险与上线前验证

**不影响首版落地，但需在验收时说明：**

1. **D1 原件形态**：本轮实采由对话提供的是**接收窗口文本**（含主机时间戳前缀），不是设备原始字节流。我没有把它逐字另存伪造成「原始样本」。正式回归请使用工具导出的 `SaveWindows*.TXT` / `ReceivedHtml-*.html` 原件；已按实采节选生成 `_analysis/2211-replay-sample.txt` 作为回归语料，但它**不等于 D1 原件**。需求 §7 的「≥30 分钟连续、含一次配置下发与一次失败上报」本样本只覆盖约 12 分钟、无下行、无失败上报，建议再补一段长跑样本。
2. **枚举覆盖**：`WORKING` / `LONG_STANDBY` / `POWERSAVE`、`MQTT Disc`、`QHTTP Save/Post/Download`、`PA0 wakeup enabled`、MQTT 重试与失败、下行 cfg/cmd/upgrade 本样本未出现，需另采或书面确认。
3. **长度字节计数**：`encode report ok(927/928)` 与 `at+qmtpub` 长度一致已核对，但 JSON 拼接上限、非 ASCII 转义下的 `strlen` 行为未验证。
4. **告警判据**：按用户口径首版不新增告警项；若后续要恢复「异常告警」粒度，需由固件方给阈值与持续时间，不能由工具侧从 SOC/电压/INV 推断。
5. **硬件层**：BLE 射频、Stop/Standby 实际电流与唤醒时刻、服务端接收记录与设备轨迹文件，仍需硬件与平台侧交叉验证；静态源码与 UI 日志不能替代。
