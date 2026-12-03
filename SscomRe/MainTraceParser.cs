using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SscomRe;

internal enum MainTraceEventKind
{
    State,
    Report,
    Sensor,
    Camera,
    Alert,
    Network,
    Downlink,
    Local,
}

internal enum MainTraceLinkState
{
    Observed,
    Active,
    Warning,
    Unobserved,
}

internal enum MainTraceReportOutcome
{
    Pending,
    Encoded,
    Submitted,
    ApiReturned,
    Success,
    Failed,
}

internal sealed record MainTraceEvent(
    DateTime Time,
    long Tick,
    MainTraceEventKind Kind,
    string Text,
    string Source,
    string Raw,
    bool Alert = false)
{
    public string Tag => Kind switch
    {
        MainTraceEventKind.State => "状态",
        MainTraceEventKind.Report => "上报",
        MainTraceEventKind.Sensor => "传感器",
        MainTraceEventKind.Camera => "拍照",
        MainTraceEventKind.Alert => "异常",
        MainTraceEventKind.Network => "网络",
        MainTraceEventKind.Downlink => "下发",
        _ => "本机",
    };
}

internal sealed record MainTraceLinkStage(
    string Label,
    string Value,
    string Sub,
    MainTraceLinkState State);

internal sealed record MainTraceDownlink(
    DateTime Time,
    long Tick,
    string Topic,
    string Summary,
    int Bytes,
    string Payload,
    string Raw,
    string State = "已收到");

/// <summary>业务时间线用的聚合事件：一次报文只保留一行结果，不展开编码/提交/API 阶段。</summary>
internal sealed record MainTraceTimelineItem(
    DateTime Time,
    long Tick,
    MainTraceEventKind Kind,
    string Direction,
    string Text,
    string Source,
    string Raw,
    bool Alert,
    bool Diagnostic = false)
{
    public string Tag => Kind switch
    {
        MainTraceEventKind.Report => "报文",
        MainTraceEventKind.State => "状态",
        MainTraceEventKind.Sensor => "传感器",
        MainTraceEventKind.Camera => "拍照",
        MainTraceEventKind.Alert => "异常",
        MainTraceEventKind.Network => "网络",
        MainTraceEventKind.Downlink => "报文",
        _ => "本机",
    };
}

internal sealed record MainTraceBindingInfo(
    int TpmsBound,
    int ThsBound,
    int DoorBound,
    string TpmsList,
    string ThsList,
    string DoorList,
    string BleScan,
    DateTime At)
{
    public static MainTraceBindingInfo Empty { get; } = new(0, 0, 0, "", "", "", "", DateTime.MinValue);
}

internal sealed record MainTraceFixInfo(
    double Latitude,
    double Longitude,
    DateTime ObservedAt,
    string Source,
    string FixState,
    double? Hdop)
{
    public string CoordinatesText =>
        Latitude.ToString("0.######", CultureInfo.InvariantCulture) + ", "
        + Longitude.ToString("0.######", CultureInfo.InvariantCulture);
}

internal sealed record MainTraceIncident(
    DateTime Time,
    string Module,
    string Severity,
    string Summary,
    string Raw,
    string Source,
    MainTraceFixInfo? ReferenceFix);

internal sealed record MainTracePowerInfo
{
    public DateTime? LastWakeAt { get; init; }
    public string LastWakeText { get; init; } = "";
    public string LastWakeSource { get; init; } = "未观测";
    public DateTime? SleepPrepareAt { get; init; }
    public string SleepPrepareText { get; init; } = "";
    public DateTime? NextWakeObservedAt { get; init; }
    public string NextWakeDeviceTime { get; init; } = "";
    public int? NextWakeWaitSeconds { get; init; }
    public string NextWakeSource { get; init; } = "";
    public int? LastWakeDurationSeconds { get; init; }
    public DateTime? LastModemWakeAt { get; init; }
    public string LastModemWakeText { get; init; } = "";
    public DateTime? BackoffAt { get; init; }
    public int? BackoffSeconds { get; init; }
    public string BackoffText { get; init; } = "";
    public DateTime? AtBusyAt { get; init; }
    public string AtBusyText { get; init; } = "";
    public DateTime? ExitPowerFailAt { get; init; }
    public string ExitPowerFailText { get; init; } = "";

    public static MainTracePowerInfo Empty { get; } = new();
}

internal sealed record MainTraceBleInfo
{
    public string McuIntervalText { get; init; } = "";
    public string McuDurationText { get; init; } = "";
    public string SocIntervalText { get; init; } = "";
    public string SocDurationText { get; init; } = "";
    public bool SocUnitKnown { get; init; }
    public string Source { get; init; } = "";
    public string McuSource { get; init; } = "";
    public string SocSource { get; init; } = "";
    public DateTime? ObservedAt { get; init; }
    public string LastFailureText { get; init; } = "";
    public DateTime? FailureAt { get; init; }

    public static MainTraceBleInfo Empty { get; } = new();
}

internal sealed record MainTraceTpmsInfo(
    string Mac,
    int? Type,
    double? PressureRaw,
    double? TemperatureC,
    int? AlarmRaw,
    int? PowerRaw,
    DateTime ObservedAt,
    string Source);

internal sealed record MainTraceTimelineCounts(
    int All,
    int Report,
    int State,
    int Network,
    int Sensor,
    int Alert,
    int Camera)
{
    public static MainTraceTimelineCounts Empty { get; } = new(0, 0, 0, 0, 0, 0, 0);
}

internal sealed record MainTraceSnapshot
{
    public bool HasData { get; init; }
    public DateTime HostTime { get; init; }
    public long Tick { get; init; }
    public string DeviceTime { get; init; } = "";
    public string ClockOffsetText { get; init; } = "";
    public string Model { get; init; } = "";
    public string Firmware { get; init; } = "";
    public string Bootloader { get; init; } = "";
    public string Frequency { get; init; } = "";
    public string MainState { get; init; } = "";
    public string SubState { get; init; } = "";

    public string Operator { get; init; } = "";
    public string AccessTech { get; init; } = "";
    public string ModemState { get; init; } = "";
    public string ModemStep { get; init; } = "";
    public int? ModemStateSeconds { get; init; }

    public string MqttState { get; init; } = "";
    public int? MqttStateSeconds { get; init; }
    public string QhttpState { get; init; } = "";
    public int? QhttpStateSeconds { get; init; }
    public string Sig { get; init; } = "";

    public string GpsPower { get; init; } = "";
    public string GpsFixState { get; init; } = "";
    public double? Hdop { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public string GpsSpeed { get; init; } = "";
    public string GpsWeak { get; init; } = "";
    public string Driving { get; init; } = "";
    public string GpsMileage { get; init; } = "";
    public string FilteredSpeed { get; init; } = "";

    public string ChargeFlag { get; init; } = "";
    public string BatteryVoltage { get; init; } = "";
    public string BatteryCurrent { get; init; } = "";
    public string BatteryPercent { get; init; } = "";
    public string BatteryCapacity { get; init; } = "";
    public string BatteryTemperature { get; init; } = "";

    public string DoorState { get; init; } = "";
    public string DoorBound { get; init; } = "";
    public string Rpd { get; init; } = "";
    public string McuBleVersion { get; init; } = "";
    public string McuBleMode { get; init; } = "";
    public string SocBleVersion { get; init; } = "";
    public string SocBleMode { get; init; } = "";
    public string TpmsBound { get; init; } = "";
    public string ThsBound { get; init; } = "";
    public string SocVersion { get; init; } = "";
    public string SocError { get; init; } = "";
    public int? SocErrorValue { get; init; }
    public string Ldr { get; init; } = "";
    public string BoardTemperature { get; init; } = "";
    public string BoardHumidity { get; init; } = "";
    public string Memory { get; init; } = "";
    public string Raw { get; init; } = "";
    public bool ParseComplete { get; init; }

    public static MainTraceSnapshot Empty { get; } = new();

    public string MainStateText => MainState.Length > 0 ? MainState : "等待";
    public string SubStateText => SubState.Length > 0 ? SubState : "—";
    public string ModelText => Model.Length > 0 ? Model : "VS2310";
    public string ModemText => ModemState.Length > 0 ? ModemState : "—";
    public string MqttText => MqttState.Length > 0 ? MqttState : "—";
    public string DoorText => DoorState.Length > 0 ? DoorState : "—";
    public string DoorLabel => DoorState switch
    {
        "OPEN" => "打开",
        "CLOSE" => "关闭",
        "INVALID" => "无效",
        _ => "—",
    };
    public string DrivingLabel => Driving switch
    {
        "IDL" => "非行驶",
        "DRI" => "行驶",
        _ => "未知",
    };
    public string FixStateText => GpsPower == "ON"
        ? (GpsFixState.Length > 0 ? GpsFixState : "—")
        : (GpsPower.Length > 0 ? GpsPower : "—");
    public string CoordinatesText =>
        Latitude is double lat && Longitude is double lon
            ? FormatCoordinate(lat) + ", " + FormatCoordinate(lon)
            : "—";
    public string SpeedText => GpsSpeed.Length > 0 ? GpsSpeed : "—";
    public string BatteryText =>
        BatteryVoltage.Length > 0 || BatteryPercent.Length > 0
            ? (BatteryVoltage.Length > 0 ? BatteryVoltage : "—") + " · "
              + (BatteryPercent.Length > 0 ? BatteryPercent : "—")
            : "—";
    public string CurrentText => BatteryCurrent.Length > 0 ? BatteryCurrent : "—";
    public string CapacityText =>
        BatteryCapacity.Length > 0 || BatteryTemperature.Length > 0
            ? (BatteryCapacity.Length > 0 ? BatteryCapacity : "—") + " · "
              + (BatteryTemperature.Length > 0 ? BatteryTemperature : "—")
            : "—";
    public string GpsText => GpsPower.Length > 0
        ? GpsPower + " · " + (GpsFixState.Length > 0 ? GpsFixState : "—")
          + (Hdop is double h ? " / " + h.ToString("0.0#", CultureInfo.InvariantCulture) : "")
        : "—";
    public string MqttSummary => MqttState.Length > 0
        ? MqttState + (MqttStateSeconds is int sec ? " " + sec.ToString(CultureInfo.InvariantCulture) + "s" : "")
        : "—";
    public string QhttpSummary => QhttpState.Length > 0
        ? QhttpState + (QhttpStateSeconds is int sec ? " " + sec.ToString(CultureInfo.InvariantCulture) + "s" : "")
        : "—";
    public string ThText =>
        BoardTemperature.Length > 0 || BoardHumidity.Length > 0
            ? (BoardTemperature.Length > 0 ? BoardTemperature : "—") + " / "
              + (BoardHumidity.Length > 0 ? BoardHumidity : "—")
            : "—";

    private static string FormatCoordinate(double value) =>
        value.ToString("0.#####", CultureInfo.InvariantCulture);
}

internal sealed record MainTraceReport
{
    public DateTime EncodedAt { get; init; }
    public long EncodedTick { get; init; }
    public int Bytes { get; init; }
    public string Topic { get; init; } = "";
    public string PayloadJson { get; init; } = "";
    public string MaskedPayload { get; init; } = "";
    public string Raw { get; init; } = "";
    public bool JsonComplete { get; init; }
    public long? SampleTime { get; init; }
    public double? SocPower { get; init; }

    public double? BatteryVoltage { get; init; }
    public double? BatteryPercent { get; init; }
    public double? DoorStatus { get; init; }
    public double? EventCode { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public double? Hdop { get; init; }
    public double? Mileage { get; init; }
    public string Band { get; init; } = "";
    public string Lac { get; init; } = "";
    public string Cid { get; init; } = "";
    public string Iccid { get; init; } = "";
    public string ThsText { get; init; } = "";
    public string ThsList { get; init; } = "";
    public int? TpmsCount { get; init; }
    public int? ThsCount { get; init; }
    public int? DoorCount { get; init; }

    public DateTime? SubmittedAt { get; init; }
    public string ApiResult { get; init; } = "";
    public DateTime? ApiAt { get; init; }
    public bool BusinessSuccess { get; init; }
    public DateTime? BusinessSuccessAt { get; init; }
    public string SuccessSource { get; init; } = "";
    public bool Failed { get; init; }
    public string Failure { get; init; } = "";

    public bool HasApi => ApiResult.Length > 0;
    public MainTraceReportOutcome Outcome =>
        BusinessSuccess ? MainTraceReportOutcome.Success
        : Failed ? MainTraceReportOutcome.Failed
        : HasApi ? MainTraceReportOutcome.ApiReturned
        : SubmittedAt is not null ? MainTraceReportOutcome.Submitted
        : JsonComplete ? MainTraceReportOutcome.Encoded
        : MainTraceReportOutcome.Pending;

    public string OutcomeText => Outcome switch
    {
        MainTraceReportOutcome.Success => "存点同步成功",
        MainTraceReportOutcome.ApiReturned => "已发布 · 等待存点确认",
        MainTraceReportOutcome.Submitted => "已发布 · 等待存点确认",
        MainTraceReportOutcome.Failed => "发布失败",
        MainTraceReportOutcome.Encoded => "编码完成 · 等待发布",
        _ => "编码中",
    };

    public string OutcomeShortText => Outcome switch
    {
        MainTraceReportOutcome.Success => "成功",
        MainTraceReportOutcome.ApiReturned => "已发布",
        MainTraceReportOutcome.Submitted => "已发布",
        MainTraceReportOutcome.Failed => "失败",
        MainTraceReportOutcome.Encoded => "已编码",
        _ => "编码中",
    };

    public string SampleTimeText => SampleTime is long sample
        ? DateTimeOffset.FromUnixTimeSeconds(sample).ToString("HH:mm:ss'Z'", CultureInfo.InvariantCulture)
        : "未观测";

    public string MaskedIccid => MaskIccid(Iccid);

    public string TopicTail
    {
        get
        {
            if (Topic.Length == 0) return "—";
            int slash = Topic.LastIndexOf('/');
            return slash >= 0 && slash + 1 < Topic.Length ? Topic.Substring(slash + 1) : Topic;
        }
    }

    public string CoordinatesText =>
        Latitude is double lat && Longitude is double lon
            ? lat.ToString("0.######", CultureInfo.InvariantCulture) + ", "
              + lon.ToString("0.######", CultureInfo.InvariantCulture)
            : "—";

    public string DeviceId
    {
        get
        {
            if (Topic.Length == 0) return "";
            string[] parts = Topic.Split('/');
            return parts.Length >= 2 ? parts[1] : "";
        }
    }

    public string MaskedDeviceId => MaskIccid(DeviceId);

    private static string MaskIccid(string value)
    {
        if (value.Length == 0) return "—";
        if (value.Length <= 8) return value;
        return value.Substring(0, 4) + "…" + value.Substring(value.Length - 4);
    }
}

internal sealed record MainTraceView
{
    public MainTraceSnapshot Snapshot { get; init; } = MainTraceSnapshot.Empty;
    public IReadOnlyList<MainTraceEvent> Events { get; init; } = Array.Empty<MainTraceEvent>();
    public IReadOnlyList<MainTraceReport> Reports { get; init; } = Array.Empty<MainTraceReport>();
    public IReadOnlyList<MainTraceDownlink> Downlinks { get; init; } = Array.Empty<MainTraceDownlink>();
    public IReadOnlyList<MainTraceTimelineItem> Timeline { get; init; } = Array.Empty<MainTraceTimelineItem>();
    public IReadOnlyList<MainTraceLinkStage> LinkStages { get; init; } = Array.Empty<MainTraceLinkStage>();
    public IReadOnlyList<string> Alerts { get; init; } = Array.Empty<string>();
    public MainTraceBindingInfo Bindings { get; init; } = MainTraceBindingInfo.Empty;
    public MainTraceFixInfo? Fix { get; init; }
    public MainTraceIncident? Incident { get; init; }
    public MainTracePowerInfo Power { get; init; } = MainTracePowerInfo.Empty;
    public MainTraceBleInfo Ble { get; init; } = MainTraceBleInfo.Empty;
    public IReadOnlyList<MainTraceTpmsInfo> Tpms { get; init; } = Array.Empty<MainTraceTpmsInfo>();
    public MainTraceTimelineCounts TimelineCounts { get; init; } = MainTraceTimelineCounts.Empty;
    public bool DoorOpenActive { get; init; }
    public DateTime? DoorOpenSince { get; init; }
    public int? LastDoorDurationSeconds { get; init; }
    public string DoorObservationSource { get; init; } = "";
    public int MqttConnectSuccessCount { get; init; }
    public int MqttRetryCount { get; init; }
    public int MqttReconnectCount { get; init; }
    public int QhttpOkCount { get; init; }
    public int QhttpErrCount { get; init; }

    public bool HasData { get; init; }
    public DateTime SessionStarted { get; init; }
    public DateTime LastUpdate { get; init; }
    public int SnapshotCount { get; init; }
    public int MalformedSnapshots { get; init; }
    public int LogicalMessageCount { get; init; }
    public int EventCount { get; init; }
    public int SocErrorSnapshots { get; init; }
    public int DoorInvalidSnapshots { get; init; }
    public string SocErrorSummary { get; init; } = "";
    public int DownlinkCount { get; init; }
    public int TxCount { get; init; }
    public string DataSent { get; init; } = "";
    public string DataRecv { get; init; } = "";
    public double? SnapshotPeriodSeconds { get; init; }

    public MainTraceReport? LastReport => Reports.Count > 0 ? Reports[0] : null;
    public int ReportCount => Reports.Count;
    public int DownlinkMessageCount => Downlinks.Count;
    public int ReportSuccessCount => Reports.Count(report => report.BusinessSuccess);
    public int ReportPublishedCount =>
        Reports.Count(report => report.SubmittedAt is not null || report.HasApi);
    public int ReportFailedCount => Reports.Count(report => report.Failed && !report.BusinessSuccess);
    public int ReportPendingCount => Reports.Count(report => !report.BusinessSuccess && !report.Failed);
    public int ReportJsonCompleteCount => Reports.Count(report => report.JsonComplete);

    public string ReportSuccessRateText
    {
        get
        {
            if (ReportCount == 0 || (ReportSuccessCount == 0 && ReportFailedCount == 0)) return "—";
            int percent = (int)Math.Round(ReportSuccessCount * 100.0 / ReportCount);
            return percent.ToString(CultureInfo.InvariantCulture) + "%";
        }
    }

    public string ReportSuccessRateDetailText => ReportCount == 0
        ? "等待上报"
        : "成功 " + ReportSuccessCount.ToString(CultureInfo.InvariantCulture)
          + " / 编码 " + ReportCount.ToString(CultureInfo.InvariantCulture);

    public string ReportIntervalAverageText
    {
        get
        {
            List<double> gaps = ReportSuccessGaps();
            return gaps.Count > 0
                ? FormatDuration(gaps.Average())
                : "—";
        }
    }

    public string ReportIntervalMaxText
    {
        get
        {
            List<double> gaps = ReportSuccessGaps();
            return gaps.Count > 0 ? FormatDuration(gaps.Max()) : "—";
        }
    }

    public int ReportIntervalSampleCount
    {
        get
        {
            int count = Reports.Count(report => report.BusinessSuccess
                && (report.SampleTime is not null || report.BusinessSuccessAt is not null));
            return Math.Max(0, count);
        }
    }

    public string ReportIntervalRangeText
    {
        get
        {
            DateTime[] times = ReportSuccessTimes();
            return times.Length >= 2
                ? times[0].ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " → "
                  + times[times.Length - 1].ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                : "—";
        }
    }

    private List<double> ReportSuccessGaps()
    {
        DateTime[] times = ReportSuccessTimes();
        var gaps = new List<double>();
        for (int i = 1; i < times.Length; i++)
        {
            double seconds = (times[i] - times[i - 1]).TotalSeconds;
            if (seconds >= 0) gaps.Add(seconds);
        }
        return gaps;
    }

    private DateTime[] ReportSuccessTimes() =>
        Reports
            .Where(report => report.BusinessSuccess)
            .Select(report => report.SampleTime is long sample
                ? DateTimeOffset.FromUnixTimeSeconds(sample).UtcDateTime
                : report.BusinessSuccessAt)
            .Where(time => time is not null)
            .Select(time => time!.Value)
            .OrderBy(time => time)
            .ToArray();

    private static string FormatDuration(double seconds)
    {
        seconds = Math.Max(0, seconds);
        if (seconds < 60) return Math.Round(seconds).ToString("0", CultureInfo.InvariantCulture) + " s";
        int minutes = (int)(seconds / 60);
        int rest = (int)Math.Round(seconds - minutes * 60);
        return rest == 60 ? (minutes + 1) + "m" : minutes + "m " + rest.ToString("00", CultureInfo.InvariantCulture) + "s";
    }

    public string SessionClockText
    {
        get
        {
            if (SessionStarted == DateTime.MinValue) return "00:00:00";
            TimeSpan span = DateTime.Now - SessionStarted;
            if (span < TimeSpan.Zero) span = TimeSpan.Zero;
            return ((int)span.TotalHours).ToString("00", CultureInfo.InvariantCulture) + ":"
                + span.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":"
                + span.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }
    }

    public string CompleteSnapshotsText =>
        SnapshotCount > 0 ? (SnapshotCount - MalformedSnapshots) + " / " + SnapshotCount : "—";
    public string SnapshotPeriodText =>
        SnapshotPeriodSeconds is double seconds ? seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" : "—";
    public double CompleteRatio =>
        SnapshotCount > 0 ? (SnapshotCount - MalformedSnapshots) / (double)SnapshotCount : 0;

    public string SourceSummary => "Main Trace";

    public string SessionText
    {
        get
        {
            if (SessionStarted == DateTime.MinValue || LastUpdate == DateTime.MinValue) return "00:00";
            TimeSpan span = LastUpdate - SessionStarted;
            if (span < TimeSpan.Zero) span = TimeSpan.Zero;
            return ((int)span.TotalMinutes).ToString("00", CultureInfo.InvariantCulture) + ":"
                + span.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}

/// <summary>
/// VS2310 Main Trace 被动解析。设备约每 200 字节插入一次软换行，断点可能落在
/// 字段名或 JSON key 中间，所以先按逻辑消息前缀切分，再把片段直接拼接。
/// 接收时间只到串口块级别，状态变化和上报阶段都标注来源，不推断未观测结果。
/// </summary>
internal sealed class MainTraceParser
{
    internal const int MaxEvents = 300;
    private const int MaxReports = 200;
    private const int MaxSyncedSamples = 128;
    private const int MaxCurrentChars = 64 * 1024;
    private const int MaxLineChars = 16 * 1024;
    private const string ReportMarker = "encode report ok(";
    private const string SnapshotEndMarker = "MEM:";

    private static readonly HashSet<string> SnapshotSectionLabels = new(StringComparer.Ordinal)
    {
        "MOD", "MQTT", "QHTTP", "SIG", "GPS", "f_spd", "BAT", "DOOR", "RPD",
        "MCU_BLE", "SOC_BLE", "TPMS", "THS", "SOC", "SOC_ERR", "LDR", "TH", "MEM",
    };

    private static readonly Regex PwdPattern = new(
        "\"pwd\"\\s*:\\s*\"[^\"]*\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex IccidPattern = new(
        "\"iccid\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex PacketCounterPattern = new(
        @"packet data counter\s+sent\s*=\s*(\d+)\s+recv\s*=\s*(\d+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex BoundPattern = new(
        @"bound\s*=\s*(\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TrailTimePattern = new(
        @"\btime:(\d{6,})\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TrailSyncPattern = new(
        @"sync_to_server\s*:\s*(\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex JsonSampleTimePattern = new(
        "\"t\"\\s*:\\s*(\\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly object _gate = new();
    private readonly Decoder _rxDecoder = Encoding.UTF8.GetDecoder();
    private char[] _rxChars = Array.Empty<char>();
    private readonly StringBuilder _line = new();
    private readonly StringBuilder _current = new();
    private readonly List<MainTraceEvent> _events = new();
    private readonly List<MainTraceReport> _reports = new();
    private readonly List<MainTraceDownlink> _downlinks = new();
    private readonly HashSet<long> _syncedSampleTimes = new();
    private readonly Queue<long> _syncedSampleOrder = new();
    private readonly Dictionary<string, int> _socErrors = new(StringComparer.Ordinal);
    private readonly JavaScriptSerializer _json = new()
    {
        MaxJsonLength = 4 * 1024 * 1024,
        RecursionLimit = 100,
    };

    private MainTraceSnapshot _snapshot = MainTraceSnapshot.Empty;
    private MainTraceView? _cachedView;
    private bool _hasCurrent;
    private bool _currentHasReportMarker;
    private bool _currentHasSnapshotEnd;
    private JsonCompletion _currentJson;
    private long _lastCharTick;
    private DateTime _sessionStarted = DateTime.MinValue;
    private DateTime _lastUpdate = DateTime.MinValue;
    private int _snapshots;
    private int _malformedSnapshots;
    private int _logicalMessages;
    private int _eventTotal;
    private int _socErrorSnapshots;
    private int _doorInvalidSnapshots;
    private int _downlinkCount;
    private int _txCount;
    private string _dataSent = "";
    private string _dataRecv = "";
    private double? _snapshotPeriod;
    private MainTraceBindingInfo _bindings = MainTraceBindingInfo.Empty;
    private MainTraceFixInfo? _lastFix;
    private MainTraceIncident? _lastIncident;
    private MainTracePowerInfo _power = MainTracePowerInfo.Empty;
    private MainTraceBleInfo _ble = MainTraceBleInfo.Empty;
    private IReadOnlyList<MainTraceTpmsInfo> _tpms = Array.Empty<MainTraceTpmsInfo>();
    private bool _doorOpenActive;
    private DateTime? _doorOpenSince;
    private int? _lastDoorDurationSeconds;
    private string _doorObservationSource = "";
    private int _mqttConnectSuccessCount;
    private int _mqttRetryCount;
    private int _mqttReconnectCount;
    private bool _mqttDisconnected;
    private long? _lastSyncedSampleTime;
    private int _qhttpOkCount;
    private int _qhttpErrCount;
    private int _timelineReportTotal;
    private int _timelineStateCount;
    private int _timelineNetworkCount;
    private int _timelineSensorCount;
    private int _timelineAlertCount;
    private int _timelineCameraCount;
    private int _timelineLocalCount;

    public void BeginSession()
    {
        lock (_gate)
        {
            if (_sessionStarted == DateTime.MinValue)
            {
                _sessionStarted = DateTime.Now;
                _cachedView = null;
            }
        }
    }

    internal void FlushPendingForTest()
    {
        lock (_gate)
        {
            if (_hasCurrent) FinalizeCurrent();
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _line.Clear();
            _rxDecoder.Reset();
            ClearCurrent();
            _events.Clear();
            _reports.Clear();
            _downlinks.Clear();
            _syncedSampleTimes.Clear();
            _syncedSampleOrder.Clear();
            _lastSyncedSampleTime = null;
            _socErrors.Clear();
            _snapshot = MainTraceSnapshot.Empty;
            _cachedView = null;
            _lastCharTick = 0;
            _sessionStarted = DateTime.MinValue;
            _lastUpdate = DateTime.MinValue;
            _snapshots = _malformedSnapshots = _logicalMessages = _eventTotal = 0;
            _socErrorSnapshots = _doorInvalidSnapshots = _downlinkCount = _txCount = 0;
            _dataSent = _dataRecv = "";
            _snapshotPeriod = null;
            _bindings = MainTraceBindingInfo.Empty;
            _lastFix = null;
            _lastIncident = null;
            _power = MainTracePowerInfo.Empty;
            _ble = MainTraceBleInfo.Empty;
            _tpms = Array.Empty<MainTraceTpmsInfo>();
            _doorOpenActive = false;
            _doorOpenSince = null;
            _lastDoorDurationSeconds = null;
            _doorObservationSource = "";
            _mqttConnectSuccessCount = _mqttRetryCount = _mqttReconnectCount = 0;
            _mqttDisconnected = false;
            _qhttpOkCount = _qhttpErrCount = 0;
            _timelineReportTotal = _timelineStateCount = _timelineNetworkCount = 0;
            _timelineSensorCount = _timelineAlertCount = _timelineCameraCount = _timelineLocalCount = 0;
        }
    }

    public void Push(byte[] data)
    {
        if (data.Length == 0) return;
        lock (_gate)
        {
            if (!LooksLikeText(data) && !_hasCurrent && _line.Length == 0) return;
            if (_sessionStarted == DateTime.MinValue)
            {
                _sessionStarted = DateTime.Now;
                _cachedView = null;
            }
            int capacity = Encoding.UTF8.GetMaxCharCount(data.Length);
            if (_rxChars.Length < capacity) _rxChars = new char[capacity];
            // 串口分包可能截断一个 UTF-8 字符，解码器在下一包接续。
            int count = _rxDecoder.GetChars(data, 0, data.Length, _rxChars, 0, flush: false);
            for (int i = 0; i < count; i++) PushChar(_rxChars[i]);
            _lastCharTick = Stopwatch.GetTimestamp();
            TryFinalizeCompleteCurrent();
        }
    }

    public void NoteTx(byte[] data)
    {
        if (data.Length == 0) return;
        lock (_gate)
        {
            _txCount++;
            _cachedView = null;
            string text = Encoding.UTF8.GetString(data).Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length == 0) return;
            string preview = text.Length > 120 ? text.Substring(0, 120) + "…" : text;
            string label = "本机发送 · " + preview;
            if (text.IndexOf("\"cmd\":\"MANUAL\"", StringComparison.Ordinal) >= 0)
                label = "本机发送 MANUAL"
                        + (text.IndexOf("door_mac", StringComparison.Ordinal) >= 0 ? " · door_mac" : "");
            AddEvent(MainTraceEventKind.Local, label, "本机 TX", text, false);
        }
    }

    public MainTraceView Snapshot()
    {
        lock (_gate)
        {
            FlushIfIdleLocked();
            if (_cachedView is not null) return _cachedView;
            MainTraceReport[] reports = _reports.ToArray();
            MainTraceDownlink[] downlinks = _downlinks.ToArray();
            MainTraceEvent[] events = _events.ToArray();
            MainTraceReport? last = reports.Length > 0 ? reports[0] : null;
            var alerts = BuildAlerts(last);
            List<MainTraceTimelineItem> timeline = BuildTimeline(reports, downlinks, events);
            return _cachedView = new MainTraceView
            {
                Snapshot = _snapshot,
                Events = events,
                Reports = reports,
                Downlinks = downlinks,
                Timeline = timeline,
                TimelineCounts = new MainTraceTimelineCounts(
                    _timelineReportTotal + _downlinkCount + _timelineStateCount + _timelineNetworkCount
                    + _timelineSensorCount + _timelineAlertCount + _timelineCameraCount + _timelineLocalCount,
                    _timelineReportTotal + _downlinkCount,
                    _timelineStateCount,
                    _timelineNetworkCount,
                    _timelineSensorCount,
                    _timelineAlertCount,
                    _timelineCameraCount),
                LinkStages = BuildLinkStages(_snapshot, last),
                Alerts = alerts,
                Bindings = _bindings,
                Fix = _lastFix,
                Incident = _lastIncident,
                Power = _power,
                Ble = _ble,
                Tpms = _tpms,
                DoorOpenActive = _doorOpenActive,
                DoorOpenSince = _doorOpenSince,
                LastDoorDurationSeconds = _lastDoorDurationSeconds,
                DoorObservationSource = _doorObservationSource,
                MqttConnectSuccessCount = _mqttConnectSuccessCount,
                MqttRetryCount = _mqttRetryCount,
                MqttReconnectCount = _mqttReconnectCount,
                QhttpOkCount = _qhttpOkCount,
                QhttpErrCount = _qhttpErrCount,
                HasData = _snapshot.HasData || _snapshots > 0 || _events.Count > 0 || _downlinks.Count > 0,
                SessionStarted = _sessionStarted,
                LastUpdate = _lastUpdate,
                SnapshotCount = _snapshots,
                MalformedSnapshots = _malformedSnapshots,
                LogicalMessageCount = _logicalMessages,
                EventCount = _eventTotal,
                SocErrorSnapshots = _socErrorSnapshots,
                DoorInvalidSnapshots = _doorInvalidSnapshots,
                SocErrorSummary = BuildSocErrorSummary(),
                DownlinkCount = _downlinkCount,
                TxCount = _txCount,
                DataSent = _dataSent,
                DataRecv = _dataRecv,
                SnapshotPeriodSeconds = _snapshotPeriod,
            };
        }
    }

    private static bool LooksLikeText(byte[] data)
    {
        int printable = 0;
        foreach (byte b in data)
            if (b is 9 or 10 or 13 || (b >= 0x20 && b != 0x7F)) printable++;
        return printable * 100 >= data.Length * 90;
    }

    private void PushChar(char c)
    {
        if (c is '\r' or '\n')
        {
            if (_line.Length > 0)
            {
                ProcessLine(_line.ToString());
                _line.Clear();
            }
            return;
        }
        _line.Append(c);
        if (_line.Length > MaxLineChars)
        {
            // 没有换行的二进制/异常流：保留尾部，避免无限增长。
            _line.Remove(0, _line.Length - MaxLineChars);
        }
    }

    private void ProcessLine(string line)
    {
        string body = line.TrimEnd();
        if (body.Length == 0) return;
        string trimmed = body.TrimStart();
        bool startsNew = IsLogicalStart(trimmed);
        if (!startsNew) startsNew = LooksLikeArtifactPrefixedStart(trimmed);
        if (startsNew)
        {
            body = trimmed;
            FinalizeCurrent();
            AppendCurrent(body);
            TryFinalizeCompleteCurrent();
            return;
        }

        if (!_hasCurrent)
        {
            AppendCurrent(body);
            return;
        }

        AppendCurrent(body);
        if (_current.Length > MaxCurrentChars)
        {
            FinalizeCurrent();
            return;
        }
        TryFinalizeCompleteCurrent();
    }

    private void AppendCurrent(string body)
    {
        int previousLength = _current.Length;
        _current.Append(body);
        _hasCurrent = true;
        if (!_currentHasReportMarker)
            _currentHasReportMarker = HasAppendedMarker(body, previousLength, ReportMarker);
        if (_current[0] == '#' && !_currentHasSnapshotEnd)
            _currentHasSnapshotEnd = HasAppendedMarker(body, previousLength, SnapshotEndMarker);
        _currentJson.Append(body);
    }

    private bool HasAppendedMarker(string body, int previousLength, string marker)
    {
        if (body.IndexOf(marker, StringComparison.Ordinal) >= 0) return true;
        // 标记可能被软换行拆开，只检查跨过本次追加边界的起点。
        int first = Math.Max(0, previousLength - marker.Length + 1);
        int last = Math.Min(previousLength - 1, _current.Length - marker.Length);
        for (int start = first; start <= last; start++)
        {
            int i = 0;
            while (i < marker.Length && _current[start + i] == marker[i]) i++;
            if (i == marker.Length) return true;
        }
        return false;
    }

    private static bool IsLogicalStart(string body)
    {
        if (body.Length == 0) return false;
        if (body[0] == '#')
        {
            if (body.Length < 10) return false;
            for (int i = 1; i <= 8; i++)
                if (i is 3 or 6 ? body[i] != ':' : !char.IsDigit(body[i])) return false;
            return true;
        }
        foreach (string prefix in LogicalStartPrefixes)
            if (body.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }

    private static readonly string[] LogicalStartPrefixes =
    {
        "[INFO", "[DEBUG", "[WARN", "[ERROR", "[TRACE",
        "receive new ", "Mainstate ", "mqtt client ", "mqtt publish ",
        "encode report ", "workingMode ", "batteryMode ", "Sensor info show:",
        "BLE ", "loading snapshot ", "snapshot command received!", "Record command received!",
        "LiveStream command received!", "gps payload ", "modem ", "tracker_config_write_data",
        "enter powersave state", "wakeup from powersave mode", "powersave wakeup adjusted",
        "Enter standby", "exit power save failed", "Modem backoff delay", "blocking AT reentry",
        "mqtt_send publish", "wakeup failed, reinit modem", "qhttp post",
        "received new pic file:", "Picture to upload", "set mcu ble", "set soc ble",
        "System Restarting",
    };

    private static bool LooksLikeArtifactPrefixedStart(string body)
    {
        if (body.Length == 0) return false;
        char first = body[0];
        if (first is not ('.' or '\\' or '\0' or '/')) return false;
        foreach (string fragment in ArtifactStartFragments)
            if (body.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static readonly string[] ArtifactStartFragments =
    {
        "enter powersave state", "wakeup from powersave mode", "powersave wakeup adjusted",
        "Enter standby", "exit power save failed", "Modem backoff delay",
        "blocking AT reentry", "blocking AT recv URC", "modem wakeup request",
        "mqtt_send publish delayed", "wakeup failed, reinit modem",
        "set mcu ble", "set soc ble", "mcu ble scan=", "soc ble scan=",
        // VT2211 的日志前缀是 ".\path\file.c(N) "，没有 2310 的 "[INFO]" 标记。下面这些
        // 业务行必须各自成条，否则编码 / 发布 / 存点三个上报阶段会粘连成一条消息，
        // ParseEvent 只处理首个分支，链路详情会丢掉「已发布」。
        "tracker_system_print_trail_point", "encode report ok(",
        "mqtt client 0 publish", "mqtt client 0 connect", "mqtt client 0 subscribe",
        "mqtt_client_open ok", "mqtt_client_close ok",
        "gps payload pubilsh success", "tracker_mqtt_send_gps_report_ext",
        "mqtt_send cmd:at+qmtpub",
    };

    private void TryFinalizeCompleteCurrent()
    {
        if (!_hasCurrent) return;
        if (_currentHasSnapshotEnd || (_currentHasReportMarker && _currentJson.Complete))
            FinalizeCurrent();
    }

    private void FlushIfIdleLocked()
    {
        if (!_hasCurrent || _lastCharTick == 0) return;
        double idle = (Stopwatch.GetTimestamp() - _lastCharTick) / (double)Stopwatch.Frequency;
        if (_current.Length < 10 && _current[0] == '#') return;
        bool structured = _current[0] == '#' || _currentHasReportMarker;
        if (idle < (structured ? 1.0 : 0.22)) return;
        FinalizeCurrent();
    }

    private struct JsonCompletion
    {
        private int _depth;
        private bool _inString;
        private bool _escape;
        public bool Complete { get; private set; }

        public void Append(string text)
        {
            if (Complete) return;
            int start = _depth == 0 ? text.IndexOf('{') : 0;
            if (start < 0) return;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (_inString)
                {
                    if (_escape) _escape = false;
                    else if (c == '\\') _escape = true;
                    else if (c == '"') _inString = false;
                    continue;
                }
                if (c == '"') _inString = true;
                else if (c == '{') _depth++;
                else if (c == '}' && --_depth == 0)
                {
                    Complete = true;
                    return;
                }
            }
        }
    }

    private void ClearCurrent()
    {
        _current.Clear();
        _hasCurrent = false;
        _currentHasReportMarker = false;
        _currentHasSnapshotEnd = false;
        _currentJson = default;
    }

    private void FinalizeCurrent()
    {
        if (!_hasCurrent || _current.Length == 0) return;
        string message = _current.ToString();
        ClearCurrent();
        _logicalMessages++;
        _cachedView = null;
        if (message[0] == '#') ParseSnapshot(message);
        else ParseEvent(message);
        _lastUpdate = DateTime.Now;
    }

    private void ParseSnapshot(string message)
    {
        DateTime host = DateTime.Now;
        long tick = Stopwatch.GetTimestamp();
        string deviceTime = "";
        if (message.Length >= 9)
        {
            deviceTime = message.Substring(1, 8);
            if (!TimeSpan.TryParseExact(deviceTime, "hh\\:mm\\:ss", CultureInfo.InvariantCulture, out _))
                deviceTime = "";
        }

        if (message.Length < 10)
        {
            _snapshots++;
            _malformedSnapshots++;
            return;
        }
        int modelEnd = message.IndexOf(":[", 10, StringComparison.Ordinal);
        if (modelEnd <= 10)
        {
            _snapshots++;
            _malformedSnapshots++;
            return;
        }
        string model = message.Substring(10, modelEnd - 10).Trim();
        string[] modelFields = Fields(Section(message, model));
        if (model.Length == 0 || modelFields.Length < 5
            || SnapshotSectionLabels.Contains(model)
            || !IsPlausibleState(modelFields[3])
            || !IsPlausibleState(modelFields[4]))
        {
            _snapshots++;
            _malformedSnapshots++;
            return;
        }

        // VT2211 沿用 2310 的头部/MOD/MQTT/QHTTP/SIG/GPS/f_spd/BAT/MEM，只把五个小写段
        // （door/tpms/ths/ble/inpl）做显式别名。型号不匹配时走原路径，VS2310 行为逐字节不变。
        bool vt2211 = model.StartsWith("VT2211", StringComparison.Ordinal);
        string[] mod = Fields(Section(message, "MOD"));
        string[] mqtt = Tokens(Section(message, "MQTT"));
        string[] qhttp = Tokens(Section(message, "QHTTP"));
        string[] gps = Fields(Section(message, "GPS"));
        string[] bat = Fields(Section(message, "BAT"));
        string[] door = Fields(vt2211 ? SectionAlias(message, "DOOR", "door") : Section(message, "DOOR"));
        string[] mcuBle = Fields(vt2211 ? SectionAlias(message, "MCU_BLE", "ble") : Section(message, "MCU_BLE"));
        string[] socBle = Fields(Section(message, "SOC_BLE"));
        string[] th = Fields(Section(message, "TH"));
        string socError = Section(message, "SOC_ERR") ?? "";
        // 2211 的 door 是槽位状态数组（无绑定数）；INV 为启动未就绪，绝不映射成 INVALID，
        // 否则每次唤醒的 STARTUP 快照都会被计成一次 DOOR INVALID 告警。
        string doorState = vt2211 ? AggregateDoor(door) : (door.Length >= 1 ? door[0] : "");
        string doorBound = vt2211 ? "" : (door.Length >= 2 ? door[1] : "");
        // 2211 的 ths 段可能带数据项（"1/3, 28.1C/65%"），界面「绑定」位只展示计数部分。
        string tpmsBound = vt2211
            ? BoundCount(SectionAlias(message, "TPMS", "tpms"))
            : (Section(message, "TPMS") ?? "");
        string thsBound = vt2211
            ? BoundCount(SectionAlias(message, "THS", "ths"))
            : (Section(message, "THS") ?? "");
        string[] mqttTokens = mqtt;
        string[] qhttpTokens = qhttp;
        string? mqttContent = Section(message, "MQTT");
        string? qhttpContent = Section(message, "QHTTP");
        if (mqttContent is not null)
        {
            int space = mqttContent.IndexOf(' ');
            mqttTokens = space > 0
                ? new[] { mqttContent.Substring(0, space).Trim(), mqttContent.Substring(space + 1).Trim() }
                : new[] { mqttContent.Trim() };
        }
        if (qhttpContent is not null)
        {
            int space = qhttpContent.IndexOf(' ');
            qhttpTokens = space > 0
                ? new[] { qhttpContent.Substring(0, space).Trim(), qhttpContent.Substring(space + 1).Trim() }
                : new[] { qhttpContent.Trim() };
        }

        int hasCore = (mod.Length > 0 ? 1 : 0) + (mqttTokens.Length > 0 ? 1 : 0)
            + (gps.Length > 0 ? 1 : 0) + (bat.Length > 0 ? 1 : 0) + (door.Length > 0 ? 1 : 0);
        var snapshot = new MainTraceSnapshot
        {
            HasData = true,
            HostTime = host,
            Tick = tick,
            DeviceTime = deviceTime,
            ClockOffsetText = ClockOffset(deviceTime, host),
            Model = model,
            Firmware = modelFields[0],
            Bootloader = modelFields[1],
            Frequency = modelFields[2],
            MainState = modelFields[3],
            SubState = modelFields[4],
            Operator = mod.Length >= 5 ? mod[0] : (mod.Length >= 3 ? mod[0] : ""),
            AccessTech = mod.Length >= 5 ? mod[1] : (mod.Length >= 3 ? mod[1] : ""),
            ModemState = mod.Length >= 5 ? mod[2] : (mod.Length >= 3 ? mod[2] : (mod.Length == 1 ? mod[0] : "")),
            ModemStep = mod.Length >= 5 ? mod[3] : "",
            ModemStateSeconds = mod.Length >= 5 ? Int(mod[4]) : null,
            MqttState = mqttTokens.Length > 0 ? mqttTokens[0] : "",
            MqttStateSeconds = mqttTokens.Length > 1 ? Int(mqttTokens[1]) : null,
            QhttpState = qhttpTokens.Length > 0 ? qhttpTokens[0] : "",
            QhttpStateSeconds = qhttpTokens.Length > 1 ? Int(qhttpTokens[1]) : null,
            Sig = Scalar(message, "SIG"),
            GpsPower = gps.Length >= 1 ? gps[0] : "",
            GpsFixState = gps.Length >= 2 ? gps[1] : "",
            Hdop = gps.Length >= 3 ? Double(gps[2]) : null,
            Latitude = gps.Length >= 4 ? Double(gps[3]) : null,
            Longitude = gps.Length >= 5 ? Double(gps[4]) : null,
            GpsSpeed = gps.Length >= 6 ? gps[5] : "",
            GpsWeak = gps.Length >= 7 ? gps[6] : "",
            Driving = gps.Length >= 8 ? gps[7] : "",
            GpsMileage = gps.Length >= 9 ? gps[8] : "",
            FilteredSpeed = Section(message, "f_spd") ?? "",
            ChargeFlag = bat.Length >= 1 ? bat[0] : "",
            BatteryVoltage = bat.Length >= 2 ? FormatVoltage(bat[1]) : "",
            BatteryCurrent = bat.Length >= 3 ? FormatCurrent(bat[2]) : "",
            BatteryPercent = bat.Length >= 4 ? bat[3].Trim() : "",
            BatteryCapacity = bat.Length >= 5 ? FormatCapacity(bat[4]) : "",
            BatteryTemperature = bat.Length >= 6 ? FormatTemperature(bat[5]) : "",
            DoorState = doorState,
            DoorBound = doorBound,
            Rpd = Section(message, "RPD") ?? "",
            // 2211 是单 BLE：ble:[V14023,scan,act_force] 第 1 项是版本，第 2/3 项是固件缓存
            // 动作而非 2310 的 FORCE/PERIOD 策略，不填入 Mode，也不伪造 SoC BLE。
            McuBleVersion = mcuBle.Length >= 1 ? mcuBle[0] : "",
            McuBleMode = vt2211 ? "" : (mcuBle.Length >= 2 ? mcuBle[1] : ""),
            SocBleVersion = socBle.Length >= 1 ? socBle[0] : "",
            SocBleMode = socBle.Length >= 2 ? socBle[1] : "",
            TpmsBound = tpmsBound,
            ThsBound = thsBound,
            SocVersion = Section(message, "SOC") ?? "",
            SocError = socError,
            SocErrorValue = Int(socError),
            Ldr = Section(message, "LDR") ?? "",
            BoardTemperature = th.Length >= 1 ? th[0] : "",
            BoardHumidity = th.Length >= 2 ? th[1] : "",
            Memory = Scalar(message, "MEM"),
            Raw = SanitizeRaw(message),
            ParseComplete = hasCore >= 3,
        };

        _snapshots++;
        if (!snapshot.ParseComplete) _malformedSnapshots++;
        if (snapshot.SocErrorValue is int error && error != 0)
        {
            _socErrorSnapshots++;
            _socErrors[socError] = _socErrors.TryGetValue(socError, out int count) ? count + 1 : 1;
        }
        if (snapshot.DoorState == "INVALID") _doorInvalidSnapshots++;

        MainTraceSnapshot previous = _snapshot;
        if (previous.HasData && host > previous.HostTime)
            _snapshotPeriod = (host - previous.HostTime).TotalSeconds;
        _snapshot = snapshot;
        _lastUpdate = host;
        if (snapshot.MainState == "STARTUP" && !string.Equals(previous.MainState, "STARTUP", StringComparison.Ordinal))
            ResetRuntimeAfterRestart();
        UpdateFix(snapshot, host);
        UpdateDoorFromSnapshot(previous, snapshot, host);

        if (!previous.HasData)
        {
            AddEvent(MainTraceEventKind.State,
                "收到首帧快照 · " + snapshot.MainStateText + " / " + snapshot.SubStateText,
                "快照", snapshot.Raw);
            return;
        }

        Changed(previous.MainState, snapshot.MainState, "主状态");
        Changed(previous.SubState, snapshot.SubState, "子状态");
        string modem = "模组 " + previous.ModemText + " → " + snapshot.ModemText;
        if (previous.ModemState.Length > 0 && snapshot.ModemState.Length > 0
            && previous.ModemState != snapshot.ModemState)
        {
            // 2211 是周期唤醒设备，上报后关模组（ACTIVATED → CLOSING → OFF）是正常流程；
            // 沿用 2310 的 OFF/CLOSING 告警会让每次唤醒都污染「最近异常」条。
            bool modemAlert = !vt2211 && snapshot.ModemState is "OFF" or "CLOSING";
            AddEvent(modemAlert ? MainTraceEventKind.Alert : MainTraceEventKind.State,
                modem, "快照推断", snapshot.Raw, modemAlert);
        }

        if (previous.MqttState.Length > 0 && snapshot.MqttState.Length > 0
            && previous.MqttState != snapshot.MqttState)
            AddEvent(MainTraceEventKind.Network,
                "MQTT " + previous.MqttText + " → " + snapshot.MqttText,
                "快照推断", snapshot.Raw);

        if (previous.DoorState.Length > 0 && snapshot.DoorState.Length > 0
            && previous.DoorState != snapshot.DoorState)
            AddEvent(snapshot.DoorState == "INVALID" ? MainTraceEventKind.Alert : MainTraceEventKind.State,
                "门磁 " + previous.DoorText + " → " + snapshot.DoorText,
                "快照推断", snapshot.Raw, snapshot.DoorState == "INVALID");

        if (previous.GpsPower.Length > 0 && snapshot.GpsPower.Length > 0
            && previous.GpsPower != snapshot.GpsPower)
            AddEvent(MainTraceEventKind.State,
                "GPS " + previous.GpsPower + " → " + snapshot.GpsPower,
                "快照推断", snapshot.Raw);

        if (previous.SocError != snapshot.SocError
            && (previous.SocError.Length > 0 || snapshot.SocError.Length > 0))
        {
            bool alert = snapshot.SocErrorValue is int value && value != 0;
            AddEvent(alert ? MainTraceEventKind.Alert : MainTraceEventKind.State,
                "SOC_ERR " + (previous.SocError.Length > 0 ? previous.SocError : "—")
                + " → " + (snapshot.SocError.Length > 0 ? snapshot.SocError : "—"),
                "快照推断", snapshot.Raw, alert);
        }

        void Changed(string before, string after, string label)
        {
            if (before.Length == 0 || after.Length == 0 || before == after) return;
            if (!IsPlausibleState(before) || !IsPlausibleState(after)) return;
            AddEvent(MainTraceEventKind.State, label + " " + before + " → " + after,
                "快照推断", snapshot.Raw);
        }
    }

    private void ResetRuntimeAfterRestart()
    {
        _lastFix = null;
        _doorOpenActive = false;
        _doorOpenSince = null;
        _doorObservationSource = "重启";
        _power = MainTracePowerInfo.Empty;
    }

    private void UpdateFix(MainTraceSnapshot snapshot, DateTime host)
    {
        if (snapshot.GpsPower != "ON") return;
        if (Int(snapshot.GpsFixState) is not int state || state is not (1 or 2)) return;
        if (snapshot.Latitude is not double lat || snapshot.Longitude is not double lon) return;
        if (double.IsNaN(lat) || double.IsInfinity(lat) || double.IsNaN(lon) || double.IsInfinity(lon)) return;
        if (lat is < -90 or > 90 || lon is < -180 or > 180) return;
        _lastFix = new MainTraceFixInfo(lat, lon, host, "GPS 快照", snapshot.GpsFixState, snapshot.Hdop);
    }

    private void UpdateDoorFromSnapshot(MainTraceSnapshot previous, MainTraceSnapshot snapshot, DateTime host)
    {
        switch (snapshot.DoorState)
        {
            case "OPEN":
                if (!_doorOpenActive)
                {
                    _doorOpenActive = true;
                    _doorOpenSince = host;
                    _doorObservationSource = "快照";
                }
                break;
            case "CLOSE":
            case "INVALID":
                if (_doorOpenActive)
                {
                    if (_doorOpenSince is DateTime since && host >= since)
                        _lastDoorDurationSeconds = (int)Math.Round((host - since).TotalSeconds);
                    _doorOpenActive = false;
                    _doorOpenSince = null;
                    _doorObservationSource = "快照";
                }
                break;
        }
    }

    private void UpdateDoorFromEvent(bool open, DateTime now, string source)
    {
        if (open)
        {
            if (!_doorOpenActive)
            {
                _doorOpenActive = true;
                _doorOpenSince = now;
                _doorObservationSource = source;
            }
        }
        else if (_doorOpenActive)
        {
            if (_doorOpenSince is DateTime since && now >= since)
                _lastDoorDurationSeconds = (int)Math.Round((now - since).TotalSeconds);
            _doorOpenActive = false;
            _doorOpenSince = null;
            _doorObservationSource = source;
        }
    }

    private static string ModuleOf(string raw, string source)
    {
        Match match = Regex.Match(raw, @"\\([A-Za-z0-9_]+\.c)\(\d+\)", RegexOptions.CultureInvariant);
        if (match.Success) return match.Groups[1].Value;
        return source;
    }

    private static string SeverityOf(string raw)
    {
        if (raw.IndexOf("[ERROR", StringComparison.OrdinalIgnoreCase) >= 0) return "ERROR";
        if (raw.IndexOf("[WARN", StringComparison.OrdinalIgnoreCase) >= 0) return "WARN";
        if (raw.IndexOf("[INFO", StringComparison.OrdinalIgnoreCase) >= 0) return "INFO";
        if (raw.IndexOf("[DEBUG", StringComparison.OrdinalIgnoreCase) >= 0) return "DEBUG";
        return "未标级";
    }

    private void ParseEvent(string message)
    {
        string text = message.Trim();
        string raw = SanitizeRaw(text);
        DateTime now = DateTime.Now;
        long tick = Stopwatch.GetTimestamp();

        if (text.IndexOf("tracker_system_print_trail_point", StringComparison.Ordinal) >= 0)
        {
            ParseTrailPoint(text, now);
            return;
        }
        if (text.IndexOf("System Restarting", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            ResetRuntimeAfterRestart();
            AddEvent(MainTraceEventKind.State, "设备重启 · Normal Reset", "设备日志", raw);
            return;
        }
        if (text.IndexOf("TB_Startup_Enter", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.State, "设备启动 · TB_Startup_Enter", "设备日志", raw);
            return;
        }

        if (text.IndexOf("enter powersave state", StringComparison.Ordinal) >= 0)
        {
            Match plan = Regex.Match(text,
                @"this wakeup lasted (\d+(?:\.\d+)?)s, next wakeup at (\d{2}:\d{2}:\d{2})\(\+(\d{2}:\d{2}:\d{2})\)",
                RegexOptions.CultureInvariant);
            if (plan.Success)
            {
                _power = _power with
                {
                    SleepPrepareAt = now,
                    SleepPrepareText = raw,
                    LastWakeDurationSeconds = double.TryParse(plan.Groups[1].Value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double lasted) ? (int)Math.Round(lasted) : null,
                    NextWakeObservedAt = now,
                    NextWakeDeviceTime = plan.Groups[2].Value,
                    NextWakeWaitSeconds = ClockSeconds(plan.Groups[3].Value),
                    NextWakeSource = "enter powersave state",
                };
                AddEvent(MainTraceEventKind.State, "系统省电计划 · 下次 " + plan.Groups[2].Value,
                    "设备日志", raw);
            }
            else
            {
                _power = _power with { SleepPrepareAt = now, SleepPrepareText = raw };
                AddEvent(MainTraceEventKind.State, "系统省电准备", "设备日志", raw);
            }
            return;
        }
        if (text.IndexOf("wakeup from powersave mode", StringComparison.Ordinal) >= 0)
        {
            _power = _power with
            {
                LastWakeAt = now,
                LastWakeText = raw,
                LastWakeSource = "未观测",
                NextWakeObservedAt = null,
                NextWakeDeviceTime = "",
                NextWakeWaitSeconds = null,
                NextWakeSource = "",
            };
            AddEvent(MainTraceEventKind.State, "系统唤醒 · 唤醒源未观测", "设备日志", raw);
            return;
        }
        if (text.IndexOf("powersave wakeup adjusted by ble force scan", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.State, "系统唤醒计划被 BLE 强扫调整", "设备日志", raw);
            return;
        }
        if (text.IndexOf("Enter standby with PA0 wakeup!", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.State, "进入 Standby · PA0 唤醒配置", "设备日志", raw);
            return;
        }
        if (text.IndexOf("mcu ble scan=", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("soc ble scan=", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            ParseBlePolicy(text, now);
            AddEvent(MainTraceEventKind.Sensor, "BLE 扫描参数已更新", "设备日志", raw);
            return;
        }
        if (text.IndexOf("ble_scan:", StringComparison.Ordinal) >= 0)
        {
            ParseBleScan(text, now);
            AddEvent(MainTraceEventKind.Sensor, "BLE 扫描配置已更新", "设备日志", raw);
            return;
        }
        if ((text.IndexOf("set mcu ble", StringComparison.OrdinalIgnoreCase) >= 0
             || text.IndexOf("set soc ble", StringComparison.OrdinalIgnoreCase) >= 0
             || text.IndexOf("sensor snapshot failed", StringComparison.OrdinalIgnoreCase) >= 0)
            && text.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            _ble = _ble with { LastFailureText = Short(text, 160), FailureAt = now };
            AddEvent(MainTraceEventKind.Alert, "BLE 配置失败 · " + Short(text, 110), "设备日志", raw, true);
            return;
        }
        if (text.IndexOf("qhttp post OK", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            _qhttpOkCount++;
            AddEvent(MainTraceEventKind.Camera, "HTTP 上传结果 · OK", "设备日志", raw);
            return;
        }
        if (text.IndexOf("qhttp post err", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            _qhttpErrCount++;
            AddEvent(MainTraceEventKind.Alert, "HTTP 上传结果 · err", "设备日志", raw, true);
            return;
        }
        if (text.IndexOf("mqtt client", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            if (text.IndexOf("connect retrying", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _mqttRetryCount++;
                AddEvent(MainTraceEventKind.Network, "MQTT 连接重试", "设备日志", raw);
                return;
            }
            if (text.IndexOf("connect ok", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (_mqttDisconnected) _mqttReconnectCount++;
                else _mqttConnectSuccessCount++;
                _mqttDisconnected = false;
                AddEvent(MainTraceEventKind.Network, "MQTT 连接成功", "设备日志", raw);
                return;
            }
            if (text.IndexOf("connect failed", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("disconnect", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _mqttDisconnected = true;
                AddEvent(MainTraceEventKind.Network, "MQTT 连接断开/失败", "设备日志", raw);
                return;
            }
        }
        if (text.IndexOf("exit power save failed", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            _power = _power with { ExitPowerFailAt = now, ExitPowerFailText = raw };
            AddEvent(MainTraceEventKind.Alert, "退出省电失败", "设备日志", raw, true);
            return;
        }
        if (text.IndexOf("Modem backoff delay", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            Match backoff = Regex.Match(text, @"Modem backoff delay (\d+) seconds", RegexOptions.IgnoreCase);
            int? seconds = backoff.Success && int.TryParse(backoff.Groups[1].Value, out int value) ? value : null;
            _power = _power with { BackoffAt = now, BackoffSeconds = seconds, BackoffText = raw };
            AddEvent(MainTraceEventKind.Network,
                "Modem 退避配置 " + (seconds is int n ? n + " 秒" : "未观测"), "设备日志", raw);
            return;
        }
        if (text.IndexOf("blocking AT reentry", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("blocking AT recv URC", StringComparison.OrdinalIgnoreCase) >= 0
            || (text.IndexOf("mqtt_send publish delayed", StringComparison.OrdinalIgnoreCase) >= 0
                && text.IndexOf("AT channel", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            _power = _power with { AtBusyAt = now, AtBusyText = raw };
            AddEvent(MainTraceEventKind.Network, "AT 通道忙 · 发布延迟", "设备日志", raw);
            return;
        }
        if (text.IndexOf("modem request to send consumed", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            AddEvent(MainTraceEventKind.Network, "Modem 请求被消费 · 等待标志快照", "设备日志", raw);
            return;
        }
        if (text.IndexOf("wakeup failed, reinit modem", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            _power = _power with { ExitPowerFailAt = now, ExitPowerFailText = raw };
            AddEvent(MainTraceEventKind.Alert, "Modem 唤醒失败 · 重新初始化", "设备日志", raw, true);
            return;
        }

        if (text.IndexOf("BLE src=door_open", StringComparison.Ordinal) >= 0)
        {
            UpdateDoorFromEvent(true, now, "门磁事件");
            AddEvent(MainTraceEventKind.Sensor, "门磁事件 · 门打开", "设备日志", raw);
            return;
        }
        if (text.IndexOf("BLE src=door_close", StringComparison.Ordinal) >= 0)
        {
            UpdateDoorFromEvent(false, now, "门磁事件");
            AddEvent(MainTraceEventKind.Sensor, "门磁事件 · 门关闭", "设备日志", raw);
            return;
        }
        if (text.IndexOf("loading snapshot START pending", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "拍照 START 等待 · " + Short(text, 90), "设备日志", raw);
            return;
        }
        if (text.IndexOf("loading snapshot SoC powered off, waiting", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "拍照等待 SoC 上电防抖", "设备日志", raw);
            return;
        }
        if (text.IndexOf("loading snapshot debounce done", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "拍照防抖完成 · 发送 START", "设备日志", raw);
            return;
        }
        if (text.IndexOf("loading snapshot START", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "拍照 START 入队", "设备日志", raw);
            return;
        }
        if (text.IndexOf("loading snapshot STOP", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "拍照 STOP 入队", "设备日志", raw);
            return;
        }
        if (text.IndexOf("received new pic file", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "图片文件已收到 · " + Short(text, 100), "设备日志", raw);
            return;
        }
        if (text.IndexOf("Picture to upload", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "图片待上传 · " + Short(text, 100), "设备日志", raw);
            return;
        }
        if (text.IndexOf("qhttp post file start", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "HTTP 上传开始 · " + Short(text, 90), "设备日志", raw);
            return;
        }
        if (text.IndexOf("snapshot command received!", StringComparison.Ordinal) >= 0
            || text.IndexOf("Record command received!", StringComparison.Ordinal) >= 0
            || text.IndexOf("LiveStream command received!", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Camera, "拍照/录像命令已收到 · 执行结果未观测", "设备日志", raw);
            return;
        }
        if (text.IndexOf("received cmd:", StringComparison.Ordinal) >= 0)
        {
            string command = After(text, "received cmd:");
            AddEvent(MainTraceEventKind.Camera, "收到命令 " + command + " · 执行结果未观测", "设备日志", raw);
            return;
        }
        if (text.IndexOf("receive new cfg:", StringComparison.Ordinal) >= 0)
        {
            AddDownlink(now, tick, "trkcfg", "设备配置", After(text, "receive new cfg:"), raw);
            return;
        }
        if (text.IndexOf("receive new cmd:", StringComparison.Ordinal) >= 0)
        {
            string payload = After(text, "receive new cmd:");
            string summary = payload.IndexOf("SnapShot", StringComparison.OrdinalIgnoreCase) >= 0 ? "SnapShot"
                : payload.IndexOf("Record", StringComparison.OrdinalIgnoreCase) >= 0 ? "Record"
                : payload.IndexOf("LiveStream", StringComparison.OrdinalIgnoreCase) >= 0 ? "LiveStream"
                : Short(payload, 32);
            AddDownlink(now, tick, "cmd", summary.Length > 0 ? summary : "命令", payload, raw);
            return;
        }
        if (text.IndexOf("receive new upgrade:", StringComparison.Ordinal) >= 0)
        {
            AddDownlink(now, tick, "upgrade", "升级请求", After(text, "receive new upgrade:"), raw);
            return;
        }
        if (text.IndexOf("Mainstate ", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.State, "主状态机 · " + Short(text.Substring(text.IndexOf("Mainstate ")), 100),
                "设备日志", raw);
            return;
        }
        if (text.IndexOf("Sensor info show:", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Sensor, "传感器绑定刷新", "设备日志", raw);
            return;
        }
        if (TryBinding(text, "tpms:", out int tpmsBound, out string tpmsList))
        {
            UpdateBindings(tpmsBound, null, null, tpmsList, null, null, null, now);
            return;
        }
        if (TryBinding(text, "ths:", out int thsBound, out string thsList))
        {
            UpdateBindings(null, thsBound, null, null, thsList, null, null, now);
            return;
        }
        if (TryBinding(text, "door:", out int doorBound, out string doorList))
        {
            UpdateBindings(null, null, doorBound, null, null, doorList, null, now);
            return;
        }
        if (text.IndexOf("ble_scan:", StringComparison.Ordinal) >= 0)
        {
            UpdateBindings(null, null, null, null, null, null, Short(After(text, "ble_scan:"), 80), now);
            return;
        }
        if (text.IndexOf("request force scan", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Sensor, "传感器强制扫描 300s", "设备日志", raw);
            return;
        }
        if (text.IndexOf("packet data counter", StringComparison.Ordinal) >= 0)
        {
            Match match = PacketCounterPattern.Match(text);
            if (match.Success)
            {
                _dataSent = match.Groups[1].Value;
                _dataRecv = match.Groups[2].Value;
            }
            return;
        }
        if (text.IndexOf("tracker_config_write_data", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Network, "配置写入 app.ini", "设备日志", raw);
            return;
        }
        if (text.IndexOf("modem wakeup request", StringComparison.Ordinal) >= 0)
        {
            _power = _power with { LastModemWakeAt = now, LastModemWakeText = raw };
            AddEvent(MainTraceEventKind.Network, "Modem 唤醒请求", "设备日志", raw);
            return;
        }
        if (text.IndexOf("SOC power on and needs modem", StringComparison.Ordinal) >= 0)
        {
            AddEvent(MainTraceEventKind.Network, "SoC 上电，请求 Modem", "设备日志", raw);
            return;
        }

        if (text.IndexOf("encode report ok(", StringComparison.Ordinal) >= 0)
        {
            int start = text.IndexOf("encode report ok(", StringComparison.Ordinal);
            int end = text.IndexOf(')', start);
            int bytes = 0;
            if (end > start)
                int.TryParse(text.Substring(start + "encode report ok(".Length,
                    end - start - "encode report ok(".Length), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out bytes);
            string json = ExtractJson(text);
            MainTraceReport report = BuildReport(now, tick, bytes, json, raw);
            _reports.Insert(0, report);
            _timelineReportTotal++;
            while (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
            AddEvent(MainTraceEventKind.Report,
                "编码 " + bytes + " B · JSON " + (report.JsonComplete ? "完整" : "未完整"),
                "设备日志", raw);
            return;
        }

        bool submit2310 = text.IndexOf("mqtt publish enter ok", StringComparison.Ordinal) >= 0;
        bool submit2211 = text.IndexOf("at+qmtpub=", StringComparison.Ordinal) >= 0;
        if (submit2310 || submit2211)
        {
            string topic;
            int len = 0;
            if (submit2310)
            {
                topic = After(text, "topic=");
                int space = topic.IndexOf(' ');
                if (space > 0) topic = topic.Substring(0, space);
                int.TryParse(After(text, "len="), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out len);
            }
            else
            {
                // VT2211: ...mqtt_send cmd:at+qmtpub=0,0,0,0,"VT2211/<IMEI>/report",927
                int marker = text.IndexOf("at+qmtpub=", StringComparison.Ordinal);
                int quote = text.IndexOf('"', marker);
                int quoteEnd = quote >= 0 ? text.IndexOf('"', quote + 1) : -1;
                topic = quoteEnd > quote ? text.Substring(quote + 1, quoteEnd - quote - 1) : "";
                int lastComma = text.LastIndexOf(',');
                if (lastComma > quoteEnd)
                    int.TryParse(text.Substring(lastComma + 1).Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out len);
            }
            MainTraceReport? report = FindReport(r => r.SubmittedAt is null, 30, now);
            if (report is not null)
                ReplaceReport(report, report with
                {
                    Topic = topic.Length > 0 ? topic : report.Topic,
                    SubmittedAt = now,
                });
            string topicTail = "—";
            if (topic.Length > 0)
            {
                int slash = topic.LastIndexOf('/');
                topicTail = slash >= 0 && slash + 1 < topic.Length ? topic.Substring(slash + 1) : topic;
            }
            AddEvent(MainTraceEventKind.Report,
                "提交 MQTT · " + (len > 0 ? len + " B" : "长度未观测") + " · " + topicTail,
                "固件观察", raw);
            return;
        }

        if (text.IndexOf("msg_id=", StringComparison.Ordinal) >= 0
            && text.IndexOf("failed", StringComparison.OrdinalIgnoreCase) < 0)
        {
            string api = ReadApiResult(text);
            long? sampleTime = ReadSampleTime(text);
            MainTraceReport? report = sampleTime is long sample
                ? _reports.FirstOrDefault(item => item.SampleTime == sample)
                : FindReport(r => !r.HasApi && !r.Failed, 30, now);
            if (report is not null)
                ReplaceReport(report, report with
                {
                    ApiResult = api,
                    ApiAt = now,
                    SubmittedAt = report.SubmittedAt ?? now,
                });
            AddEvent(MainTraceEventKind.Report, "发布 API 返回 " + api, "固件观察", raw);
            return;
        }

        if (text.IndexOf("gps payload pubilsh success", StringComparison.Ordinal) >= 0
            || text.IndexOf("gps payload publish success", StringComparison.Ordinal) >= 0)
        {
            MainTraceReport? report = _lastSyncedSampleTime is long sample
                ? _reports.FirstOrDefault(item => item.SampleTime == sample && item.BusinessSuccess)
                : null;
            bool matched = report?.BusinessSuccessAt is DateTime syncedAt
                           && (now - syncedAt).TotalSeconds <= 30;
            AddEvent(MainTraceEventKind.Report,
                matched ? "发布成功日志 · 存点时间戳匹配" : "发布成功日志 · 等待存点确认",
                "固件观察", raw);
            return;
        }

        if (text.IndexOf("publish failed", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("publish enter failed", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("notify mqtt publish failed", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("encode report failed", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("report payload too large", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            long? sampleTime = ReadSampleTime(text);
            MainTraceReport? report = sampleTime is long sample
                ? _reports.FirstOrDefault(item => item.SampleTime == sample)
                : FindReport(r => !r.Failed, 30, now);
            string failure = Short(text, 100);
            if (report is not null)
                ReplaceReport(report, report with { Failed = true, Failure = failure });
            AddEvent(MainTraceEventKind.Alert, "上报失败 · " + failure, "固件观察", raw, true);
            return;
        }

        if (text.IndexOf("command dispatch failed", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("expired", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("Record stop ignored", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            AddEvent(MainTraceEventKind.Alert, Short(text, 110), "设备日志", raw, true);
            return;
        }

        if (text.IndexOf("BLE Alarm Event queue full", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            AddEvent(MainTraceEventKind.Alert, "BLE 报警队列已满", "设备日志", raw, true);
            return;
        }
        if (LooksLikeError(text))
        {
            AddEvent(MainTraceEventKind.Alert, Short(text, 110), "设备日志", raw, true);
        }
    }

    private void ParseTrailPoint(string text, DateTime now)
    {
        Match timeMatch = TrailTimePattern.Match(text);
        Match syncMatch = TrailSyncPattern.Match(text);
        if (!timeMatch.Success || !syncMatch.Success) return;
        if (!long.TryParse(timeMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                out long sampleTime) || sampleTime <= 0) return;
        if (syncMatch.Groups[1].Value != "1") return;
        RememberSyncedSample(sampleTime);
        _lastSyncedSampleTime = sampleTime;
        MarkReportSuccess(sampleTime, now);
    }

    private void MarkReportSuccess(long sampleTime, DateTime now)
    {
        MainTraceReport? report = _reports.FirstOrDefault(item => item.SampleTime == sampleTime);
        if (report is null || report.BusinessSuccess) return;
        ReplaceReport(report, report with
        {
            BusinessSuccess = true,
            BusinessSuccessAt = now,
            SuccessSource = "存点时间戳匹配",
        });
    }

    private void RememberSyncedSample(long sampleTime)
    {
        if (_syncedSampleTimes.Add(sampleTime))
            _syncedSampleOrder.Enqueue(sampleTime);
        while (_syncedSampleOrder.Count > MaxSyncedSamples)
            _syncedSampleTimes.Remove(_syncedSampleOrder.Dequeue());
    }

    private static long? ReadSampleTime(string text)
    {
        Match match = JsonSampleTimePattern.Match(text);
        if (!match.Success) return null;
        return long.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
            out long sampleTime) && sampleTime > 0
            ? sampleTime
            : null;
    }

    private MainTraceReport BuildReport(DateTime now, long tick, int bytes, string json, string raw)
    {
        var report = new MainTraceReport
        {
            EncodedAt = now,
            EncodedTick = tick,
            Bytes = bytes,
            PayloadJson = json,
            MaskedPayload = SanitizeRaw(json),
            Raw = SanitizeRaw(raw),
        };
        if (json.Length == 0) return report;
        try
        {
            object? root = _json.DeserializeObject(json);
            if (root is not Dictionary<string, object> obj) return report with { JsonComplete = false };
            long? sampleTime = Number(Path(obj, "t")) is double rawSample && rawSample > 0
                ? (long)Math.Round(rawSample)
                : null;
            report = report with
            {
                JsonComplete = true,
                SampleTime = sampleTime,
                BatteryVoltage = Number(Path(obj, "sta", "bat")),
                BatteryPercent = Number(Path(obj, "sta", "soc")),
                DoorStatus = Number(Path(obj, "sta", "doorStatus")),
                EventCode = Number(Path(obj, "sta", "event")),
                Latitude = Number(Path(obj, "gps", "lat")),
                Longitude = Number(Path(obj, "gps", "lng")),
                Hdop = Number(Path(obj, "gps", "hdop")),
                Mileage = Number(Path(obj, "stats", "mileage")),
                SocPower = Number(Path(obj, "SoC", "SoC_status")),
                Band = Text(Path(obj, "nwinfo", "band")),
                Lac = Text(Path(obj, "nwinfo", "lac")),
                Cid = Text(Path(obj, "nwinfo", "cid")),
                Iccid = Text(Path(obj, "info", "iccid")),
                TpmsCount = Count(Path(obj, "sensor", "bleTpms")),
                ThsCount = Count(Path(obj, "sensor", "thSensor")),
                DoorCount = Count(Path(obj, "sensor", "bleDoor")),
                ThsText = FirstThs(Path(obj, "sensor", "thSensor")),
                ThsList = ListText(Path(obj, "sensor", "thSensor")),
            };
            List<MainTraceTpmsInfo> tpms = ParseTpms(Path(obj, "sensor", "bleTpms"), now);
            if (tpms.Count > 0) _tpms = tpms;
            if (sampleTime is long confirmedSample && _syncedSampleTimes.Contains(confirmedSample))
            {
                report = report with
                {
                    BusinessSuccess = true,
                    BusinessSuccessAt = now,
                    SuccessSource = "存点时间戳匹配",
                };
            }
        }
        catch (Exception)
        {
            report = report with { JsonComplete = false };
        }
        return report;
    }

    private void UpdateBindings(int? tpms, int? ths, int? door, string? tpmsList, string? thsList,
        string? doorList, string? scan, DateTime at)
    {
        _bindings = _bindings with
        {
            TpmsBound = tpms ?? _bindings.TpmsBound,
            ThsBound = ths ?? _bindings.ThsBound,
            DoorBound = door ?? _bindings.DoorBound,
            TpmsList = tpmsList ?? _bindings.TpmsList,
            ThsList = thsList ?? _bindings.ThsList,
            DoorList = doorList ?? _bindings.DoorList,
            BleScan = scan ?? _bindings.BleScan,
            At = at,
        };
    }

    private MainTraceReport? FindReport(Func<MainTraceReport, bool> predicate, int seconds, DateTime now)
    {
        foreach (MainTraceReport report in _reports)
        {
            if (!predicate(report)) continue;
            if ((now - report.EncodedAt).TotalSeconds > seconds) return null;
            return report;
        }
        return null;
    }

    private void ReplaceReport(MainTraceReport report, MainTraceReport replacement)
    {
        int index = _reports.IndexOf(report);
        if (index >= 0) _reports[index] = replacement;
    }

    private void AddDownlink(DateTime time, long tick, string topic, string summary, string payload, string raw)
    {
        _downlinkCount++;
        string clean = SanitizeRaw(payload.Trim());
        int bytes = Encoding.UTF8.GetByteCount(clean);
        _downlinks.Insert(0, new MainTraceDownlink(time, tick, topic, summary,
            bytes, clean, Short(raw, 500)));
        while (_downlinks.Count > MaxReports) _downlinks.RemoveAt(_downlinks.Count - 1);
        string label = topic switch
        {
            "cmd" => "下发命令",
            "upgrade" => "下发升级",
            _ => "下发配置",
        };
        AddEvent(MainTraceEventKind.Downlink, label + " · " + Short(summary, 80), "固件观察", raw);
    }

    private List<MainTraceTimelineItem> BuildTimeline(MainTraceReport[] reports,
        MainTraceDownlink[] downlinks, MainTraceEvent[] events)
    {
        var items = new List<MainTraceTimelineItem>();
        foreach (MainTraceReport report in reports)
        {
            DateTime when = report.BusinessSuccessAt ?? report.ApiAt ?? report.SubmittedAt ?? report.EncodedAt;
            string result = report.Outcome switch
            {
                MainTraceReportOutcome.Success => "成功",
                MainTraceReportOutcome.ApiReturned or MainTraceReportOutcome.Submitted => "已发布 · 待存点确认",
                MainTraceReportOutcome.Failed => "失败",
                MainTraceReportOutcome.Encoded => "已编码",
                _ => "编码中",
            };
            string text = "↑ report " + report.Bytes + " B · " + result;
            string evidence = report.Outcome switch
            {
                MainTraceReportOutcome.Success =>
                    "存点 " + report.SampleTimeText + " · time=t 匹配",
                MainTraceReportOutcome.ApiReturned =>
                    "发布 API 返回 · 等待存点 t=" + report.SampleTimeText,
                MainTraceReportOutcome.Failed => "publish failed · " + report.Failure,
                MainTraceReportOutcome.Submitted =>
                    "mqtt publish enter ok · 等待存点 t=" + report.SampleTimeText,
                MainTraceReportOutcome.Encoded => "encode report ok(" + report.Bytes + ") · 待存点",
                _ => "encode report ok(" + report.Bytes + ")",
            };
            items.Add(new MainTraceTimelineItem(when, report.EncodedTick, MainTraceEventKind.Report,
                "↑", text, "固件观察", report.Raw.Length > 0 ? report.Raw : evidence, false));
        }
        foreach (MainTraceDownlink downlink in downlinks)
        {
            items.Add(new MainTraceTimelineItem(downlink.Time, downlink.Tick, MainTraceEventKind.Report,
                "↓", "↓ " + downlink.Topic + " " + downlink.Summary + " · 已收到",
                "固件观察", downlink.Payload, false));
        }
        foreach (MainTraceEvent ev in events)
        {
            if (ev.Kind is MainTraceEventKind.Report or MainTraceEventKind.Downlink) continue;
            bool diagnostic = IsDiagnosticEvent(ev);
            items.Add(new MainTraceTimelineItem(ev.Time, ev.Tick, ev.Kind, "", ev.Text, ev.Source, ev.Raw, ev.Alert, diagnostic));
        }
        items.Sort((a, b) =>
        {
            int byTime = b.Time.CompareTo(a.Time);
            return byTime != 0 ? byTime : b.Tick.CompareTo(a.Tick);
        });
        return items.Count > MaxEvents ? items.GetRange(0, MaxEvents) : items;
    }

    private static bool IsDiagnosticEvent(MainTraceEvent ev)
    {
        if (ev.Kind == MainTraceEventKind.State)
        {
            return !(ev.Text.StartsWith("主状态 ", StringComparison.Ordinal)
                     || ev.Text.StartsWith("子状态 ", StringComparison.Ordinal)
                     || ev.Text.StartsWith("系统", StringComparison.Ordinal)
                     || ev.Text.StartsWith("GPS 电源", StringComparison.Ordinal)
                     || ev.Text.StartsWith("GPS 有效定位", StringComparison.Ordinal)
                     || ev.Text.StartsWith("设备重启", StringComparison.Ordinal)
                     || ev.Text.StartsWith("设备启动", StringComparison.Ordinal));
        }
        if (ev.Kind == MainTraceEventKind.Network)
        {
            return !(ev.Text.IndexOf("配置写入", StringComparison.Ordinal) >= 0
                     || ev.Text.IndexOf("MQTT 连接成功", StringComparison.Ordinal) >= 0
                     || ev.Text.IndexOf("MQTT 连接断开", StringComparison.Ordinal) >= 0);
        }
        return false;
    }

    private void AddEvent(MainTraceEventKind kind, string text, string source, string raw, bool alert = false)
    {
        DateTime now = DateTime.Now;
        long tick = Stopwatch.GetTimestamp();
        string shortText = Short(text, 180);
        string shortRaw = Short(raw, 500);
        _events.Insert(0, new MainTraceEvent(now, tick, kind, shortText, source, shortRaw, alert));
        while (_events.Count > MaxEvents) _events.RemoveAt(_events.Count - 1);
        _eventTotal++;
        switch (kind)
        {
            case MainTraceEventKind.State:
                _timelineStateCount++;
                break;
            case MainTraceEventKind.Network:
                _timelineNetworkCount++;
                break;
            case MainTraceEventKind.Sensor:
                _timelineSensorCount++;
                break;
            case MainTraceEventKind.Alert:
                _timelineAlertCount++;
                break;
            case MainTraceEventKind.Camera:
                _timelineCameraCount++;
                break;
            case MainTraceEventKind.Local:
                _timelineLocalCount++;
                break;
        }
        if (alert)
            _lastIncident = new MainTraceIncident(now, ModuleOf(shortRaw, source), SeverityOf(shortRaw),
                Short(shortText, 120), shortRaw, source, _lastFix);
    }

    private List<string> BuildAlerts(MainTraceReport? last)
    {
        var alerts = new List<string>();
        if (!_snapshot.HasData && _snapshots == 0)
        {
            alerts.Add("等待主日志数据");
            return alerts;
        }
        if (_socErrors.Count > 0)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> pair in _socErrors.OrderByDescending(pair => pair.Value))
                parts.Add("SOC_ERR=" + pair.Key + " ×" + pair.Value.ToString(CultureInfo.InvariantCulture) + "（本段）");
            alerts.Add(string.Join(" · ", parts));
        }
        if (_doorInvalidSnapshots > 0)
            alerts.Add("DOOR INVALID ×" + _doorInvalidSnapshots.ToString(CultureInfo.InvariantCulture) + "（历史）");
        if (last is not null && last.Outcome == MainTraceReportOutcome.ApiReturned)
            alerts.Add("最近上报等待存点确认");
        else if (last is not null && last.Outcome == MainTraceReportOutcome.Submitted)
            alerts.Add("最近上报等待存点确认");
        else if (last is not null && last.Failed && !last.BusinessSuccess)
            alerts.Add("最近上报失败");
        if (last is not null && !last.JsonComplete)
            alerts.Add("最近上报 JSON 未完整");
        if (_malformedSnapshots > 0)
            alerts.Add("快照解析失败 ×" + _malformedSnapshots.ToString(CultureInfo.InvariantCulture));
        return alerts;
    }

    private List<MainTraceLinkStage> BuildLinkStages(MainTraceSnapshot s, MainTraceReport? report)
    {
        var stages = new List<MainTraceLinkStage>(6);
        if (!s.HasData)
        {
            stages.Add(new("模组", "等待", "MOD", MainTraceLinkState.Unobserved));
            stages.Add(new("驻网", "等待", "运营商", MainTraceLinkState.Unobserved));
            stages.Add(new("数据", "等待", "PDP", MainTraceLinkState.Unobserved));
            stages.Add(new("MQTT", "等待", "状态", MainTraceLinkState.Unobserved));
            stages.Add(new("最近发布", "等待", "上报", MainTraceLinkState.Unobserved));
            stages.Add(new("云端", "未观测", "无回执", MainTraceLinkState.Unobserved));
            return stages;
        }

        MainTraceLinkState modemState = s.ModemState switch
        {
            "ACTIVATED" => MainTraceLinkState.Observed,
            "POWERSAVE" => MainTraceLinkState.Active,
            "OFF" or "CLOSING" => MainTraceLinkState.Warning,
            "" => MainTraceLinkState.Unobserved,
            _ => MainTraceLinkState.Active,
        };
        stages.Add(new("模组", s.ModemText,
            s.ModemStep.Length > 0 ? s.ModemStep + (s.ModemStateSeconds is int ms ? " " + ms + "s" : "") : "状态",
            modemState));
        stages.Add(new("驻网", s.Operator.Length > 0 ? s.Operator : "—",
            s.AccessTech.Length > 0 ? s.AccessTech : "运营商",
            s.Operator.Length > 0 ? MainTraceLinkState.Observed : MainTraceLinkState.Unobserved));
        stages.Add(new("数据", s.ModemStep.Length > 0 ? s.ModemStep : "—",
            s.ModemState == "ACTIVATED" ? "已激活" : "低功耗保持",
            s.ModemStep.Length > 0 ? MainTraceLinkState.Active : MainTraceLinkState.Unobserved));

        MainTraceLinkState mqttState = s.MqttState switch
        {
            "Conn." => MainTraceLinkState.Observed,
            "Conn" => MainTraceLinkState.Active,
            "Idle" => MainTraceLinkState.Observed,
            "Pub" => MainTraceLinkState.Active,
            "" or "--" => MainTraceLinkState.Unobserved,
            _ => MainTraceLinkState.Active,
        };
        stages.Add(new("MQTT", s.MqttState.Length > 0 ? s.MqttState : "—",
            s.MqttStateSeconds is int mqttSec ? mqttSec + "s" : "状态", mqttState));

        string publishValue = report is null ? "等待" : report.Bytes + " B";
        string publishSub = report is null ? "上报"
            : report.BusinessSuccess ? "存点同步成功"
            : report.Failed ? "发布失败"
            : report.SubmittedAt is not null || report.HasApi ? "已发布 · 待存点确认"
            : report.OutcomeText;
        MainTraceLinkState publishState = report is null ? MainTraceLinkState.Unobserved
            : report.BusinessSuccess ? MainTraceLinkState.Observed
            : report.Failed ? MainTraceLinkState.Warning
            : report.SubmittedAt is not null || report.HasApi ? MainTraceLinkState.Active
            : MainTraceLinkState.Unobserved;
        stages.Add(new("最近发布", publishValue, publishSub, publishState));
        stages.Add(new("云端", "未观测", "无回执", MainTraceLinkState.Unobserved));
        return stages;
    }

    private string BuildSocErrorSummary()
    {
        if (_socErrors.Count == 0) return "";
        var parts = new List<string>();
        foreach (KeyValuePair<string, int> pair in _socErrors.OrderByDescending(pair => pair.Value))
            parts.Add("SOC_ERR=" + pair.Key + " ×" + pair.Value.ToString(CultureInfo.InvariantCulture));
        return string.Join(" · ", parts);
    }

    private static string ExtractJson(string text)
    {
        int start = text.IndexOf('{');
        if (start < 0) return "";
        int depth = 0;
        bool inString = false;
        bool escape = false;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (escape) escape = false;
                else if (c == '\\') escape = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) return text.Substring(start, i - start + 1);
            }
        }
        return "";
    }

    private static object? Path(object? root, params string[] keys)
    {
        object? current = root;
        foreach (string key in keys)
        {
            if (current is not Dictionary<string, object> dict) return null;
            if (!dict.TryGetValue(key, out current)) return null;
        }
        return current;
    }

    private static double? Number(object? value)
    {
        if (value is null) return null;
        if (value is int i) return i;
        if (value is long l) return l;
        if (value is double d) return d;
        if (value is decimal m) return (double)m;
        if (value is float f) return f;
        if (value is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            return parsed;
        return null;
    }

    private static string Text(object? value) => value switch
    {
        null => "",
        string s => s,
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private static int? Count(object? value) => value is object[] array ? array.Length : null;

    private static string FirstThs(object? value)
    {
        if (value is not object[] array || array.Length == 0 || array[0] is not object[] first)
            return "";
        if (first.Length < 5) return "";
        double? temp = Number(first[3]);
        double? hum = Number(first[4]);
        if (temp is double t)
        {
            if (Math.Abs(t - 8880) < 0.01) return "无效";
            string tempText = (t / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " °C";
            return hum is double h ? tempText + " / " + h.ToString("0", CultureInfo.InvariantCulture) + "%" : tempText;
        }
        return "";
    }

    private static List<MainTraceTpmsInfo> ParseTpms(object? value, DateTime now)
    {
        var result = new List<MainTraceTpmsInfo>();
        if (value is not object[] array) return result;
        foreach (object? item in array)
        {
            if (item is not object[] fields || fields.Length < 6) continue;
            string mac = Text(fields[0]);
            if (mac.Length == 0) continue;
            int? type = Number(fields[1]) is double typeValue ? (int)Math.Round(typeValue) : null;
            double? pressure = Number(fields[2]);
            double? temperature = Number(fields[3]) is double temp ? temp / 10.0 : null;
            int? alarm = Number(fields[4]) is double alarmValue ? (int)Math.Round(alarmValue) : null;
            int? power = Number(fields[5]) is double powerValue ? (int)Math.Round(powerValue) : null;
            result.Add(new MainTraceTpmsInfo(mac, type, pressure, temperature, alarm, power, now, "上报 JSON"));
        }
        return result;
    }

    private static int? ClockSeconds(string value)
    {
        if (TimeSpan.TryParseExact(value, "hh\\:mm\\:ss", CultureInfo.InvariantCulture, out TimeSpan span))
            return (int)Math.Round(span.TotalSeconds);
        return null;
    }

    private void ParseBlePolicy(string text, DateTime now)
    {
        Match mcu = Regex.Match(text,
            @"mcu ble scan=\d+.*?scan_interval=(\d+)(ms|s).*?scan_duration=(\d+)(ms|s)",
            RegexOptions.CultureInvariant);
        if (mcu.Success)
        {
            _ble = _ble with
            {
                McuIntervalText = mcu.Groups[1].Value + " " + mcu.Groups[2].Value,
                McuDurationText = mcu.Groups[3].Value + " " + mcu.Groups[4].Value,
                Source = "mcu ble scan",
                McuSource = "mcu ble scan",
                ObservedAt = now,
            };
        }
        Match soc = Regex.Match(text,
            @"soc ble scan=\d+.*?scan_interval=(\d+)(ms|s).*?scan_duration=(\d+)(ms|s)",
            RegexOptions.CultureInvariant);
        if (soc.Success)
        {
            _ble = _ble with
            {
                SocIntervalText = soc.Groups[1].Value + " " + soc.Groups[2].Value,
                SocDurationText = soc.Groups[3].Value + " " + soc.Groups[4].Value,
                SocUnitKnown = true,
                Source = "soc ble scan",
                SocSource = "soc ble scan",
                ObservedAt = now,
            };
        }
    }

    private void ParseBleScan(string text, DateTime now)
    {
        Match match = Regex.Match(text,
            @"mcu_ble=\[(\d+),(\d+)\](ms|s)?[\s\S]*?soc_ble=\[(\d+),(\d+)\](ms|s)?",
            RegexOptions.CultureInvariant);
        if (!match.Success) return;
        string mcuUnit = match.Groups[3].Value;
        string socUnit = match.Groups[6].Value;
        string mcuInterval = match.Groups[1].Value + (mcuUnit.Length > 0 ? " " + mcuUnit : " · 单位未观测");
        string mcuDuration = match.Groups[2].Value + (mcuUnit.Length > 0 ? " " + mcuUnit : " · 单位未观测");
        string socInterval;
        string socDuration;
        bool socKnown = socUnit.Length > 0;
        if (socKnown)
        {
            socInterval = match.Groups[4].Value + " " + socUnit;
            socDuration = match.Groups[5].Value + " " + socUnit;
        }
        else
        {
            socInterval = match.Groups[4].Value + " / " + match.Groups[5].Value + " · 单位未观测";
            socDuration = "";
        }
        _ble = _ble with
        {
            McuIntervalText = mcuInterval,
            McuDurationText = mcuDuration,
            SocIntervalText = socInterval,
            SocDurationText = socDuration,
            SocUnitKnown = socKnown,
            Source = "Sensor info show",
            McuSource = "Sensor info show",
            SocSource = "Sensor info show",
            ObservedAt = now,
        };
    }

    private static string ListText(object? value)
    {
        if (value is not object[] array) return "";
        return array.Length.ToString(CultureInfo.InvariantCulture) + " 条";
    }

    private static bool TryBinding(string text, string prefix, out int bound, out string list)
    {
        bound = 0;
        list = "";
        int start = text.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0) return false;
        Match match = BoundPattern.Match(text, start);
        if (!match.Success) return false;
        bound = int.TryParse(match.Groups[1].Value, out int value) ? value : 0;
        int listStart = text.IndexOf('[', start);
        int listEnd = listStart >= 0 ? text.IndexOf(']', listStart) : -1;
        if (listStart >= 0 && listEnd > listStart)
            list = text.Substring(listStart + 1, listEnd - listStart - 1);
        return true;
    }

    private static string ReadApiResult(string text)
    {
        string id = After(text, "msg_id=");
        int comma = id.IndexOf(',');
        if (comma > 0) id = id.Substring(0, comma);
        int end = 0;
        while (end < id.Length && (char.IsDigit(id[end]) || id[end] == '-')) end++;
        id = id.Substring(0, end);
        string result = After(text, "result=");
        int endResult = 0;
        while (endResult < result.Length && (char.IsDigit(result[endResult]) || result[endResult] == '-')) endResult++;
        result = result.Substring(0, endResult);
        if (id.Length == 0 && result.Length == 0) return "结果未观测";
        return "msg_id " + (id.Length > 0 ? id : "—") + " / result " + (result.Length > 0 ? result : "—");
    }

    private static string After(string text, string marker)
    {
        int index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return "";
        string value = text.Substring(index + marker.Length).Trim();
        return value;
    }

    private static string ClockOffset(string deviceTime, DateTime host)
    {
        if (deviceTime.Length == 0) return "";
        if (!TimeSpan.TryParseExact(deviceTime, "hh\\:mm\\:ss", CultureInfo.InvariantCulture, out TimeSpan device))
            return "";
        TimeSpan diff = device - host.TimeOfDay;
        if (diff < TimeSpan.FromHours(-12)) diff += TimeSpan.FromHours(24);
        if (diff > TimeSpan.FromHours(12)) diff -= TimeSpan.FromHours(24);
        if (Math.Abs(diff.TotalMinutes) < 1) return "±0";
        int hours = (int)Math.Truncate(diff.TotalHours);
        int minutes = Math.Abs(diff.Minutes);
        string sign = diff.TotalMinutes >= 0 ? "+" : "-";
        return sign + Math.Abs(hours).ToString(CultureInfo.InvariantCulture) + "h"
               + (minutes > 0 ? minutes.ToString(CultureInfo.InvariantCulture) + "m" : "");
    }

    private static string SanitizeRaw(string text)
    {
        string clean = text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Replace("\0", "");
        clean = PwdPattern.Replace(clean, "\"pwd\":\"••••••\"");
        clean = IccidPattern.Replace(clean, match =>
        {
            string value = match.Groups[1].Value;
            string masked = value.Length > 8
                ? value.Substring(0, 4) + "…" + value.Substring(value.Length - 4)
                : value;
            return "\"iccid\":\"" + masked + "\"";
        });
        return clean.Length > 2000 ? clean.Substring(0, 2000) + "…" : clean;
    }

    private static bool LooksLikeError(string text) =>
        text.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0
        || text.IndexOf("failure", StringComparison.OrdinalIgnoreCase) >= 0
        || text.IndexOf(" error", StringComparison.OrdinalIgnoreCase) >= 0
        || text.IndexOf("Error:", StringComparison.OrdinalIgnoreCase) >= 0
        || text.IndexOf("错误", StringComparison.Ordinal) >= 0
        || text.IndexOf("超时", StringComparison.Ordinal) >= 0
        || text.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;

    private static string Short(string text, int max) =>
        text.Length <= max ? text : text.Substring(0, max) + "…";

    private static string[] Fields(string? content)
    {
        if (string.IsNullOrEmpty(content)) return Array.Empty<string>();
        string[] parts = content!.Split(',');
        for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
        return parts;
    }

    private static bool IsPlausibleState(string value)
    {
        if (value.Length == 0 || value.IndexOf('.') >= 0) return false;
        return !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }

    private static string[] Tokens(string? content)
    {
        if (string.IsNullOrEmpty(content)) return Array.Empty<string>();
        string[] parts = content!.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        return parts;
    }

    private static string? Section(string text, string key)
    {
        string marker = key + ":[";
        int start = text.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return null;
        start += marker.Length;
        int end = text.IndexOf(']', start);
        if (end < 0) return null;
        return text.Substring(start, end - start).Trim();
    }

    /// <summary>VT2211 小写段别名。保持 Ordinal 精确匹配，不把 Section 整体改成忽略大小写。</summary>
    private static string? SectionAlias(string text, string primary, string alias) =>
        Section(text, primary) ?? Section(text, alias);

    /// <summary>取 "reported/bound" 计数，丢弃逗号后的数据项。</summary>
    private static string BoundCount(string? content)
    {
        string text = (content ?? "").Trim();
        if (text.Length == 0) return "";
        int comma = text.IndexOf(',');
        return (comma >= 0 ? text.Substring(0, comma) : text).Trim();
    }

    /// <summary>
    /// VT2211 的 door 段是槽位状态数组。任一有效槽位 OPEN 即开门，全部有效槽位 CLOSE 才关门；
    /// 含 INV 且无有效开门时不给结论——INV 是启动未就绪，不是故障，也不计入 DOOR INVALID。
    /// </summary>
    private static string AggregateDoor(string[] slots)
    {
        bool open = false, close = false, unknown = false;
        foreach (string slot in slots)
        {
            switch (slot.Trim())
            {
                case "OPEN": open = true; break;
                case "CLOSE": close = true; break;
                default: unknown = true; break;
            }
        }
        if (open) return "OPEN";
        return close && !unknown ? "CLOSE" : "";
    }

    private static string Scalar(string text, string key)
    {
        string marker = key + ":";
        int index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return "";
        int start = index + marker.Length;
        int end = start;
        while (end < text.Length && !char.IsWhiteSpace(text[end]) && text[end] != ']') end++;
        return text.Substring(start, end - start).Trim();
    }

    private static int? Int(string text) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;

    private static double? Double(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

    private static string FormatVoltage(string raw)
    {
        string text = raw.Trim();
        if (text.Equals("N/A", StringComparison.OrdinalIgnoreCase) || text.Length == 0) return "—";
        if (text.EndsWith("V", StringComparison.OrdinalIgnoreCase))
        {
            string number = text.Substring(0, text.Length - 1).Trim();
            return number + " V";
        }
        return text;
    }

    private static string FormatCurrent(string raw)
    {
        string text = raw.Trim();
        if (text.Equals("N/A", StringComparison.OrdinalIgnoreCase) || text.Length == 0) return "—";
        if (text.EndsWith("mA", StringComparison.OrdinalIgnoreCase))
            return text.Substring(0, text.Length - 2).Trim() + " mA";
        return text;
    }

    private static string FormatCapacity(string raw)
    {
        string text = raw.Trim();
        if (text.Equals("N/A", StringComparison.OrdinalIgnoreCase) || text.Length == 0) return "—";
        if (text.EndsWith("mAH", StringComparison.OrdinalIgnoreCase))
            return text.Substring(0, text.Length - 3).Trim() + " mAh";
        return text;
    }

    private static string FormatTemperature(string raw)
    {
        string text = raw.Trim();
        if (text.Equals("N/A", StringComparison.OrdinalIgnoreCase) || text.Length == 0) return "—";
        if (text.EndsWith("C", StringComparison.OrdinalIgnoreCase))
            return text.Substring(0, text.Length - 1).Trim() + " °C";
        return text;
    }
}
