# VT2211 Trace 监控日志规则

## 1. 范围和证据

- 目标：依据 Main Trace，支持截图中的设备概览、状态、网络、定位、电源、外设、报文、业务时间线、链路与电源详情以及会话摘要。
- 对照本工作区源码，默认版本为 `1.62.45`（`USER/Adaption/anytrek_config.h`）；实际以快照中的固件版本和设备构建配置为准。不同版本、编译开关和 Trace 来源可能改变字段及日志，未知字段应保留原文。
- 本文为**源码静态分析和工具侧推荐规则**，截图仅提供展示需求，不代表设备已经实测输出全部例子。未进行固件编译、串口实测或硬件验证。
- 本项目 NRF BLE 扫描策略是共享的，截图中的 MCU BLE / SoC BLE 双卡片不能照搬为两个独立扫描器；没有证据的卡片显示“未观测/不适用”。策略缓存和状态快照均不证明射频实际扫描或传感器收到广播。

源码位置：`USER/Tracker/TrackerBehavior.c:731`、`USER/Tracker/TrackerBehavior.h:17`、`HAL/HAL_Modem.c:4326`、`HAL/HAL_GPS.c:990`、`HAL/HAL_Ble.c:911`、`USER/COMM/TrackerMqtt.c:1650`、`USER/COMM/TrackerReport.c:145`、`USER/Tracker/trackerSystem.c:1135`。

## 2. 输入、时间与通用约定

1. 输入是连续串口字节流，支持 CRLF、拆包、多个日志粘连和多行 JSON。按字节重组，完整行才解析；保留原始字节、接收时间和解析错误。`文件路径(行号)` 是不稳定前缀，不依赖具体路径、行号或空格数；事件正文仍须精确匹配。对于超长、截断、接收中断和编码错误设置大小/时间上限，标记不完整并重新同步，不把部分数据当完整 JSON。
2. 每条记录保留：本机接收时间、设备快照时间（若有）、原文、数据来源和解析状态。接收时间用于时间线与超时；`#HH:MM:SS` 是设备本地时分秒，无日期，不能直接推断 UTC 或跨日顺序。报文 `t` 和轨迹点 `time` 是 UTC 秒；保留原始整数。设备 RTC 可能跳变，不能以设备时钟计算会话时长。
3. `—` / 未观测 / 无数据 / 不适用分别显示；无日志不等于正常、无故障、未绑定或失败。来源字段单独缓存并显示接收时间、是否过期；历史数据必须标记为历史，不可混成当前值。未知枚举按原文展示，不强行归类。
4. 一次面板会话以开始采集为起点，关闭并重新开启后重新计数；设备重启另建运行段，不清除会话累计。串口断连、日志丢失、Trace 来源改变、时钟回拨时中断跨段推断，恢复后从新观察开始。
5. 脱敏展示和复制：默认隐藏设备 ID、密码 `info.pwd`、ICCID、MAC、经纬度、服务器、URL、topic 和原始下行内容；复制原文应显式提示包含敏感数据。

## 3. 状态快照

### 3.1 识别和质量

Main Trace 快照以 `#HH:MM:SS <model>:[...]` 开始，正文含多个命名字段，通常以 `MEM:<n>` 结束；如 `#23:06:24 VT2211:[1.62.45,4.0.15,48MHz,BATTERY,SENSOR_ACQ] MOD:[OFF] GPS:[ON,2,0.9,22.70473,113.81227,0km/h,N,IDL,11m] f_spd:[1km/h] BAT:[0,3.76V,0mA,42%] BLE:[0] MEM:1234`。这个样例仅用于规则说明。

建议起始匹配：`#(?<time>\d{2}:\d{2}:\d{2})\s+(?<model>[^\s:]+):\[(?<header>[^\]]*)\]`；再按字段名分别解析，允许字段缺失、顺序变化和未来增加字段，`BLE:[...]` 与 `ble:[...]` 必须区分大小写。只匹配 VT2211 或用户明确选择的设备配置，避免不同设备规则混用。

完整快照可定义为：合法头部、完整行、合法 `MOD`、`GPS`、`BAT` 和 `MEM`；可选字段不计为必需。记录完整数/候选数/解析失败数；必须说明这是**工具解析完整率**，不是设备健康率或日志零丢失证明。截图中的 9/9 不能证明设备输出的所有快照均被接收。接收间隔和频率取同一运行段完整快照的相邻本机接收时间统计，暂停或断连时不外推；仅有一条时显示“未观测”，不固定假定 1 秒。

### 3.2 设备与状态

| 字段 | 解析与展示规则 |
|---|---|
| `<model>:[fw,bl,clock,main,sub]` | 型号、MCU 固件、Bootloader、主频、主状态、子状态。按 5 个位置解析；未知版本不套用未经验证的其他版本映射。 |
| `main` | `STARTUP` 启动、`WORKING` 外电工作、`BATTERY` 电池工作、`LONG_STANDBY` 长待机、`POWERSAVE` 省电流程、`LOW_PWR`、`POWERDOWN`、`UPDATING`、`TESTMODE`、`SENSORTEST`、`STORAGEMODE`；保留原值。 |
| `sub` | `IDLE` 空闲、`VIB_DET` 振动检测、`GPS_ACQ` 定位采集、`SENSOR_ACQ` 传感器采集、`PACKAGE` 组包、`DATA_UL` 上传、`HEARTBEAT` 原样保留。仅说明当前快照变量，不保证每个瞬态都被捕获。 |
| 状态切换 | 同一连续运行段中相邻有效快照值不同时产生“快照推断”的 `old → new`；重启、断连、缺快照后不补造中间状态。`Mainstate <state> Entered Event:<event>` 是固件直接状态事件，保留 event。两种来源分别标注，避免重复计算。 |
| `BLE:[n]` | 通用 BLE 版本数值，按原值显示；与小写 `ble` 中的 `Vn` 可能重复，不能理解成两颗独立 BLE。没有独立 SoC 固件信息则显示未观测。 |
| `MEM:n` | 固件内存状态原值；源码快照未在此处证明其单位及告警阈值，不添加百分比或健康判断。 |

### 3.3 网络与通信

| 日志 | 字段与规则 |
|---|---|
| `MOD:[OFF]`、`MOD:[CLOSING]` | 仅有模组状态；本快照没有 MQTT、QHTTP、SIG 时标记当前未提供，历史值不得标为当前。 |
| `MOD:[operator,act,state,step,seconds]` | 运营商、接入技术、模组状态、初始化步骤、状态停留秒数。状态包括 `OFF/INIT/POWERSAVE/ACTIVATED/CLOSING/UNKNOWN`；步骤原样显示。`ACTIVATED` 不等于服务端可用。 |
| `MQTT:[state seconds]` 或 `MQTT:[--]` | `Idle/Init/Open/Close/Conn/Sub/Pub/Conn./Disc`，其中 `Conn` 为连接过程、`Conn.` 为已连接状态；秒数是状态持续时间，`--` 为未初始化/未知。 |
| `QHTTP:[state seconds]` | `Idle/Save/Post/Download`；秒数为该状态持续时间。 |
| `SIG:n` | 原始信号值，保留数值，未核实模组及单位时不换算 dBm。`nwinfo.lac/cid` 来自报文中缓存的网络信息，只能标注该报文的网络信息。 |

### 3.4 定位与电池

`GPS:[ON,state,hdop,lat,lon,speedkm/h,weak,driving,distancem] f_spd:[speedkm/h]`：依次是定位状态码、HDOP、纬度、经度、速度、信号弱标记 `W/N`、行驶状态、分段里程、滤波速度。原样保存状态码及未知行驶枚举，检查数值范围及单位；坐标显示最近有效观察时同时显示采集来源、接收时刻和“新鲜度未确认”，避免把缓存坐标当实时定位。`GPS:[其他状态]` 不携带定位数据；保留最近坐标但标历史，不能推断 GPS 一定已定位。

`BAT:[charging,voltageV,currentmA,soc%]` 对应 `is_charging`、电压、电流、SOC；充电状态以该标志为准，不以电流符号单独推断。容量和温度不在该快照中，可从报文 `sta.capacity`、`sta.batTemp/10` 读取并标记为报文时点值；缺失显示未观测。报文 `gps.hdop` 是源码将 HDOP 乘 10 后的数值，显示前除以 10，与快照单位区分。

## 4. 链路、电源与 BLE 详情

| 类别 | 匹配文本或结构 | 展示与边界 |
|---|---|---|
| 启动 | `System Restarting from "Normal Reset"...` 或 `"Standby Wakeup"...` | 设备启动/待机唤醒事件；前者不进一步推断具体复位原因，后者不推断具体唤醒引脚。一个启动横幅形成一个新运行段，重复行原样留存。 |
| 省电准备 | `enter powersave state!` | 进入省电流程的准备日志，不证明 Stop 实际成功或已经唤醒。 |
| 省电计划 | `enter powersave state, this wakeup lasted <秒>s, next wakeup at HH:MM:SS(+HH:MM:SS)` | 显示日志中的本次运行时长、计划设备本地时刻及计划间隔。时刻无日期，设备时间可能被校准；不得声称必定按时唤醒。 |
| Standby 计划 | `this wakeup lasted <秒>s, next wakeup at HH:MM:SS(+HH:MM:SS),(... ) PA0 Wakeup disabled` | 独立识别同样的时长与计划字段，并保留括号中的额外原始数据；该路径打印 PA0 禁用。还有 `next wakeup 3600s,PA0 wakeup enabled` 和 `Enter standby with PA0 wakeup!`，按原文显示。 |
| BLE 调整 | `wakeup adjusted by BLE hold_scan: remaining=<n>s, wakeup=<n>s, original=<n>s.` | 记录 Hold 剩余及计划调整；不认为这是额外独立唤醒源。 |
| BLE 状态 | `ble:[Vn,idle]`、`ble:[Vn,scan,act_period]`、`ble:[Vn,scan,act_force]`、`ble:[Vn,scan,act_2521]`、`ble:[Vn,conn,...]` | 小写字段反映固件缓存的状态/动作，连接状态可覆盖 `scan`。直连动作与共享广播扫描会相互影响；不是 RF 验证。 |
| BLE 策略 | `BLE policy update: mode=<period/force>, charging=<n>, moving=<n>, mandatory=<n>, hold=<n>, remain:<n>, scan=[<interval>,<duration>]` | 显示固件策略、触发条件、剩余秒数及扫描配置原值；具体参数单位和芯片生效须结合对应版本及设备验证。日志由策略流程产生，不能证明配置写入或射频扫描成功。该行仅在策略变化时输出。 |
| BLE 诊断 | `BLE connect busy, skip current connect.`、`BLE sensor connect required, aborting current scan.`、`BLE not ready, skip sensor ... acquisition!`、`Sensor ... connection timeout!` | 分类为诊断事件，保留原文与时间。超时属于该次连接超时，不推广为传感器永久故障。 |
| Modem 恢复细分 | 唤醒请求、退避、AT 通道忙、退出省电失败 | 本次未找到与截图各项一一对应的稳定 Main Trace 格式；保持未观测，不依据状态停留时间创造事件或次数。 |

## 5. 外设明细

### 5.1 快照

- `inpl:[<mV>mV,<power>%,<present/absent/none/unknown>,spec:<n>]`：在位传感器缓存，`none` 是固件映射的 fault 状态；不可从未知推断箱体是否在位。`spec` 是阈值，不是频谱数组。
- `tpms:[reported/bound, <kPa>kPa/<C>C, ...]`：有效项最多显示 6 个，顺序按固件遍历；无 MAC，不能把第 N 个有效项直接绑定到第 N 个 MAC 或轮位。`reported/bound` 是固件缓存计数，不等同物理实时在线数。
- `ths:[reported/bound, <C>C/<humidity>%, ...]`：有效项最多 3 个，同样无 MAC。
- `door:[CLOSE,OPEN,INV,...]`：仅已绑定槽位、配置顺序，`INV` 不等于打开或关闭。缺少该字段不能认定未绑定。快照门状态与报文整体门状态来源和时间不同，应分别保存。

### 5.2 编码上报 JSON

`encode report ok(<length>):` 后重组 JSON；`length` 是固件 `strlen` 的字节长度。结构完整且 JSON 解码成功才统计 JSON 完整；长度不一致、截断、非法编码均标记异常并保留原文。也允许工具只观察到 JSON 一部分，避免误判为固件组包失败。上报 `sensor` 按 MAC 显示，不从顺序推断轮位。

| JSON 路径 | 数组顺序及规则 |
|---|---|
| `sensor.bleTpms[]` | `[mac,type,pressure,temperature_x10,alarm,power]`；温度除以 10。当前工程轨迹日志对压力标注 kPa，但协议原始单位和其他版本仍需对照设备验证；不自行设置告警阈值。`alarm`、`power` 保留原值；当前源码此处未对无效 TPMS 样本统一替换，因此不可仅凭存在数组就认定有效。 |
| `sensor.thSensor[]` | `[mac,type,power,temperature_x10,humidity]`；温度除以 10，原始 `8880` 是当前代码无效温度标记，应显示无效而非 888°C；湿度原样展示。 |
| `sensor.bleDoor[]` | `[mac,type,power,state]`；状态 `0` 关闭、`1` 打开、`255` 无效。无效样本的 power 也被编码为 0，不能据此判为电池耗尽。 |
| `sta.doorStatus` | 整体门状态 `0` 关闭、`1` 打开、`255` 无法判断。当前固件聚合逻辑为任一门开即开，全部已绑定门有效且关闭才关闭，否则无效；上报轨迹点可能带有事件覆盖，按报文原值显示。 |
| `sensor.container` | `mac/type/power/containerInPlace`，可选 `spectrum`；按字段原值展示。 |

类型值以本固件 `USER/Adaption/adaption.h` 为准：THS=1、TPMS=4、DOOR=5。整体门持续时间是**工具观察区间**：从首次观察到 OPEN 起按接收时间计算；CLOSE 结束，INVALID、断连、重启或来源不连续时冻结/截断并标记不完整，不跨缺口拼接，不宣称为实际开门总时长。`Door open/closed` 是业务事件，不自动替代带时点的报文整体状态。

## 6. 报文、时间线与会话摘要

### 6.1 事件识别

| 匹配 | 类别和含义 |
|---|---|
| `encode report ok(<length>):` + JSON | 上报编码完成，计一次编码；不等于已发布。记录 JSON `t`、设备 ID 和原文。 |
| `mqtt client <id> publish "<topic>" "<payload>" ok, msg_id=<id>, result=0` | 固件从模组发布结果识别成功。识别 report topic 并解析 payload 时，可以关联一次 report 发布；其他 topic 单独分类。引号中可能包含 JSON 转义或较长内容，应解析边界，不能用贪婪正则截取 JSON。 |
| `gps payload pubilsh success` | 固件 report 发布成功路径日志，`pubilsh` 拼写按源码保留。与紧邻同一操作的 publish ok 不重复计数；单独出现只能记“观察到 report 发布成功”，不能凭它恢复报文内容或时间。 |
| `mqtt client ... publish ... failed`、`report content failed: ret=...`、`tracker_mqtt_send_gps_report_ext ret=...` | 记录对应层级失败日志与原文；不要把同一次重试的多条失败当作多个唯一失败报文。失败日志格式中可能包含无效数值，不能依赖所有参数均可解析。 |
| `mqtt client <id> connect ok result=... retcode=...`、`connect retrying...`、`connect failed ...` | 连接成功、重试、失败事件计数。连接成功首次不算重连；只有同一连续观察段内先观察到连接失效/断开，再观察到成功，才能计观察到的重连，否则显示未知。 |
| `qhttp post OK:`、`qhttp post err:`、`Http Get ok`、`Http Get failed` | 分类为固件日志观察到的 HTTP 操作结果，上传和下载分开。源码 `POSTFILE` 使用 `%x` 解析并比较 `0x200`，因此 `post OK/err` 是固件自身分类，须保留原始 URC；不能直接宣称 HTTP 标准状态或端到端成功。 |
| `receive new cfg:` / `receive new cmd:` / `receive new upgrade:` | 下行类型和原始内容；不等于命令执行成功。必须完整收集多行内容并脱敏。 |
| `tracker_system_print_trail_point:` 后的 `time:<n>`、`sync_to_server:<0/1>` | 一个多行轨迹块。`0` 为本地轨迹点打印，`1` 为上传成功处理路径打印；两者都可能出现，不能简单把每块都算成新存点。源码对应写入后的打印和成功路径，`sync_to_server:1` 不能单独证明文件持久化一定成功。 |

### 6.2 报文关联和统计

1. 建立候选链：本地轨迹块 `time` → 编码 JSON `t` → 同 topic/payload 的 publish ok → `sync_to_server:1` 轨迹块。优先按完整 payload 精确关联发布，轨迹点按设备运行段和 UTC 整数时间关联；记录每条来源的接收时间、原文引用与置信度。
2. 同秒重复 `t`、历史补发、缓存覆盖、缺少报文、断连、重启、交错输出时，时间戳不是唯一 ID：保留多个候选并标记歧义，不猜测一对一；禁止用就近时间强制关联。对无唯一匹配的成功事件只统计观察到的发布成功，不计入“轨迹匹配成功”。
3. 编码数＝观察到的编码事件数；发布成功数＝去重后的 report 发布成功事件数；匹配成功数＝唯一匹配到编码及 `sync_to_server:1` 轨迹块的数量。待确认＝存在编码但无可唯一匹配结果的数量，包含丢日志和歧义，**不等于失败**。失败日志数与唯一失败报文数分别统计；无法唯一关联时只展示失败日志数。
4. 若展示截图所示成功率，定义为 `唯一匹配成功的编码数 / 编码数`，分母为 0 显示 `—`；必须标注“本会话观察匹配率”，不是服务端接收率或设备真实成功率。编码数、发布事件和匹配数的差异可由截获起点、日志丢失、重试造成。
5. 上报间隔：从唯一匹配成功的**不同轨迹点**提取 UTC `time`，按时间排序，相邻差值计算平均和最大间隔，并显示样本数、统计起止范围；少于两个点为 `—`。跨重启、时间回拨、歧义和缺失时分段，不能把接收时间当存点时间。最大间隔不能证明中途设备没有其他成功上报。
6. 时间线每条保留“直接设备日志/快照推断/工具计算”来源。业务事件采用有限白名单：状态变更、上报编码与结果、链路连接与失败、省电计划、传感器异常和重启；通用 `error` 字符串仅作为原文检索，不自动认定设备异常。
7. 最近异常只统计明确匹配的异常事件，显示类型、时间和原文；无匹配显示“本会话未观测到异常，不代表设备正常”。`SOC_ERR` 未在本次源码检索中找到稳定日志协议，保留未观测，不依据 SOC 数值自行推断。`DOOR INVALID` 次数需声明统计对象：以完整快照中至少一个 `INV` 的快照数，或整体报文 `sta.doorStatus=255` 的报文数，分开计数，不混为设备故障次数。

## 7. 实现验收样例

以下是建议的解析器测试输入和期望，并非现场采集日志。所有示例均需覆盖任意串口分片、多个记录合并和文件行号变化。

1. `#23:06:24 VT2211:[1.62.45,4.0.15,48MHz,BATTERY,SENSOR_ACQ] MOD:[OFF] GPS:[ON,2,0.9,22.70473,113.81227,0km/h,N,IDL,11m] f_spd:[1km/h] BAT:[0,3.76V,0mA,42%] BLE:[0] MEM:1234`：解析 BATTERY/SENSOR_ACQ、模组 OFF、GPS 状态 2 和电池 3.76 V；MQTT、QHTTP、SIG 显示本快照未提供。
2. 连续快照 `IDLE → GPS_ACQ → SENSOR_ACQ`：生成两条“快照推断”变更。中间断连则不声称发生了全部中间过程。
3. `ble:[V5,scan,act_force]` 及 `BLE policy update: mode=force, charging=1, moving=0, mandatory=0, hold=1, remain:60, scan=[5,3]`：显示共享 BLE 的 FORCE 策略和来源；不得显示 RF 验证成功或自动推算另一个 BLE 的状态。
4. `door:[CLOSE,INV,OPEN]`：保留三个槽位；快照至少一个无效，整体趋势不能仅凭缺失历史计算。`sta.doorStatus=255` 时整体门状态显示无效；`sensor.bleDoor` 中 `["A",5,0,255]` 不显示电量耗尽。
5. `sensor.thSensor=[["A",1,80,8880,50]]`：温度显示无效；`sensor.bleTpms=[["B",4,700,-25,0,90]]`：温度显示 -2.5°C，报警码为 0；不从数组顺序推出轮位。
6. 编码成功但日志在发布前断开：编码数加一、待确认加一，成功率按本会话观察规则计算，不记失败。重复 `t` 则关联歧义，不能计为唯一匹配成功。
7. 同一 report 的 `publish ... ok` 与 `gps payload pubilsh success`：仅计一次发布成功；随后 `sync_to_server:1` 与 `t` 唯一匹配才计轨迹匹配成功。仅有成功提示而无 payload 时，不强行关联。
8. `qhttp post err: +QHTTPPOSTFILE: ...`：原样显示固件分类及 URC，不自动等同 HTTP 标准错误码。非法或截断 JSON 仅增加解析失败/不完整数，不增加 JSON 完整数。
9. 两个连续存点 UTC 为 1000、1300 且均唯一匹配：间隔样本 1，平均和最大 300 秒；只有一个点时显示 `—`。重启、断连、同秒歧义时分段。

## 8. 上线前需补充的现场验证

- 使用目标设备和实际构建，录制包含启动、定位、外电/电池、Stop/Standby、MQTT 重试/成功、上下行报文、各传感器有效及无效数据的完整 Main Trace，核对版本差异与日志分片。
- 同时核对设备配置、MQTT 模组 URC、服务端接收记录及设备轨迹文件，确认各层关联条件和丢日志行为；检查报文长度的字节计数及 JSON 拼接上限。
- BLE 以寄存器读回、设备实际广播采集或射频证据验证；省电和计划唤醒以电流、时钟及实际唤醒记录验证。静态源码与 UI 日志不能替代硬件验证。
