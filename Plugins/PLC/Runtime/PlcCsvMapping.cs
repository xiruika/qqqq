using System.Globalization;
using System.IO;

namespace Plugins.PLC;

internal static class PlcCsvMapping
{
    public static (string[] Header, string[] Fields) Map(ProductionData data)
    {
        var values = data.Values;
        return data.Kind switch
        {
            PlcDataKind.Coil when values.Count >= 32 => (CoilHeaders, Coil(values)),
            PlcDataKind.Battery when values.Count >= 43 => (BatteryHeaders, Battery(values)),
            PlcDataKind.Exclude when values.Count >= 9 => (ExcludeHeaders, Exclude(values)),
            _ => throw new InvalidDataException($"{data.Kind} 收到 {values.Count} 项，未达到 CY121 数据长度。")
        };
    }

    private static string[] Coil(IReadOnlyList<string> v) =>
    [
        v[0], v[1], v[2], v[3], v[30], Polarity(v[31]), v[4], v[5], v[6], v[7],
        Result(v[8], "1"), Scale(v[9]), v[10], v[11], v[12], .. Scale(v, 13, 9),
        Result(v[22], "1"), Reason(Defect, v[23]), .. Scale(v, 24, 6)
    ];

    private static string[] Battery(IReadOnlyList<string> v)
    {
        string[] alignment = ["", "", "", "", "", "", "", ""];
        if (v.Count >= 51)
            alignment = Measurements(v, 43);
        var extended = new string[21];
        if (v.Count >= 72)
        {
            extended =
            [
                Result(v[51], "1"), Scale(v[52]), Scale(v[53]), v[54], .. Scale(v, 57, 9),
                Result(v[66], "1"), Reason(Defect, v[67]), Scale(v[55]), Scale(v[56]), .. Scale(v, 68, 4)
            ];
        }

        return
        [
            v[0], v[1], v[2], v[3], v[39], Polarity(v[40]), v[4], v[5], v[6], v[7], v[8], v[9],
            Scale(v[11]), v[12] + "#", v[13] == "1" ? "C" : v[13] == "2" ? "D" : "E", v[14],
            v.Count >= 74 ? v[72] : "", v.Count >= 74 ? v[73] : "",
            .. Measurements(v, 15), .. (v[40] == "1" ? Enumerable.Repeat("/", 8) : Measurements(v, 23)),
            .. alignment, Scale(v[31]), Scale(v[32]), v[33], v[34], v[35], v[36], v[37], v[38],
            Result(v[41], "0"), Result(v[42], "0"), .. extended
        ];
    }

    private static string[] Exclude(IReadOnlyList<string> v)
    {
        var (station, reasons) = v[6] switch
        {
            "1" => ("线扫", Defect), "2" => ("尺寸", Size),
            "3" => ("C预定位", Rectify), "4" => ("C对齐度", Align),
            "5" => ("D预定位", Rectify), "6" => ("D对齐度", Align),
            "7" => ("E预定位", Rectify), "8" => ("E对齐度", Align),
            _ => ("", null)
        };
        return [v[0], v[1], v[2], v[8], v[3], v[4], Polarity(v[5]), station,
            reasons == null ? "" : Reason(reasons, v[7]), v[7]];
    }

    private static string[] Measurements(IReadOnlyList<string> v, int i) =>
    [
        Scale(v[i + 3]), Scale(v[i + 2]), Scale(v[i + 5]), Scale(v[i + 4]),
        Scale(v[i + 1]), Scale(v[i]), Scale(v[i + 7]), Scale(v[i + 6])
    ];

    private static string Polarity(string value) => value == "1" ? "正极" : "负极";
    private static string Result(string value, string ok) => value == ok ? "OK" : "NG";
    private static string Scale(string value) =>
        (int.Parse(value, CultureInfo.InvariantCulture) / 100m).ToString("F2", CultureInfo.InvariantCulture);
    private static IEnumerable<string> Scale(IReadOnlyList<string> v, int start, int count) =>
        Enumerable.Range(start, count).Select(i => Scale(v[i]));
    private static string Reason(Dictionary<int, string> reasons, string value) =>
        int.TryParse(value, CultureInfo.InvariantCulture, out var code) ? reasons.GetValueOrDefault(code, "-") : "-";

    // Headers and reason codes from CY121 DataSet/ParamSet_Mes.cs.
    private static readonly string[] CoilHeaders =
    [
        "设备编号", "生产时间", "操作员", "工单代码", "极片ID", "极片极性",
        "上卷时间", "极卷卷号", "裁断模具编号", "极耳裁切模具编号", "极性判定", "极卷张力(N)",
        "切刀次数", "裁断模具次数", "极耳裁切模具次数", "极片头宽", "极片尾宽", "极片左高",
        "极片右高", "极耳头宽", "极耳尾宽", "极耳高度", "极耳长肩宽", "极耳短肩宽",
        "尺寸判定", "缺陷内容", "极耳正面带料高度", "极耳反面带料高度", "正面除尘风速(m/s)", "正面离子风电压(V)",
        "反面除尘风速(m/s)", "反面离子风电压(V)"
    ];

    private static readonly string[] BatteryHeaders =
    [
        "设备编号", "生产时间", "操作员", "工单代码", "极片ID", "极片极性",
        "裸电芯条码", "正极极卷卷号", "负极极卷卷号", "隔膜卷号", "蓝胶1卷号", "蓝胶2卷号",
        "隔膜张力(N)", "叠片台号", "叠片工位", "叠片层数", "负极层数", "正极层数",
        "正/负极Og(左上角-上间距)", "正/负极Og(左上角-左间距)", "正/负极Og(右上角-上间距)", "正/负极Og(右上角-右间距)", "正/负极Og(左下角-下间距)", "正/负极Og(左下角-左间距)",
        "正/负极Og(右下角-下间距)", "正/负极Og(右下角-右间距)", "负/隔膜Og(左上角-上间距)", "负/隔膜Og(左上角-左间距)", "负/隔膜Og(右上角-上间距)", "负/隔膜Og(右上角-右间距)",
        "负/隔膜Og(左下角-下间距)", "负/隔膜Og(左下角-左间距)", "负/隔膜Og(右下角-下间距)", "负/隔膜Og(右下角-右间距)", "相邻同极性Og(左上角-上间距)", "相邻同极性Og(左上角-左间距)",
        "相邻同极性Og(右上角-上间距)", "相邻同极性Og(右上角-右间距)", "相邻同极性Og(左下角-下间距)", "相邻同极性Og(左下角-左间距)", "相邻同极性Og(右下角-下间距)", "相邻同极性Og(右下角-右间距)",
        "叠片台除尘风速(m/s)", "离子风电压(V)", "叠片工位隔膜切刀寿命", "叠片工位1#压刀寿命", "叠片工位2#压刀寿命", "叠片工位3#压刀寿命",
        "叠片工位4#压刀寿命", "二维码胶纸切刀寿命", "单层对齐度结果", "电芯对齐度结果", "极性判定", "极卷张力(N)",
        "送料长度", "切刀次数", "极片头宽", "极片尾宽", "极片左高", "极片右高",
        "极耳头宽", "极耳尾宽", "极耳高度", "极耳长肩宽", "极耳短肩宽", "尺寸判定",
        "缺陷内容", "极耳正面带料高度", "极耳反面带料高度", "正面除尘风速(m/s)", "正面离子风电压(V)", "反面除尘风速(m/s)",
        "反面离子风电压(V)"
    ];

    private static readonly string[] ExcludeHeaders =
    [
        "设备编号", "操作员", "工单代码", "极片ID", "极卷卷号", "踢废时间",
        "极片极性", "踢废工位", "踢废原因", "备注"
    ];

    private static readonly Dictionary<int, string> Defect = new()
    {
        [-1] = "接收数据超时", [-2] = "真空报警", [1] = "极片找边失败", [2] = "带料找边失败", [3] = "白边找边失败", [4] = "极片胶带",
        [5] = "单面涂布或粘辊", [6] = "未辊压", [7] = "露箔", [8] = "破损", [9] = "边缘掉粉", [10] = "边缘裂纹",
        [11] = "横向划痕", [12] = "竖向划痕", [13] = "白斑或突出", [14] = "黑斑或气泡", [15] = "带料缺陷", [16] = "白边缺陷",
        [17] = "带料高度", [18] = "白边宽度", [19] = "极片头宽", [20] = "极片尾宽", [21] = "极片下高", [22] = "极片上高",
        [23] = "极耳喷码", [24] = "极耳未裁断", [25] = "无极片", [26] = "极片缺片", [27] = "极片跑偏", [28] = "碎屑或掉粉",
        [29] = "上线扫检测NG", [30] = "尺寸检测NG", [31] = "极片接带", [255] = "其他异常"
    };

    private static readonly Dictionary<int, string> Size = new()
    {
        [-1] = "接收数据超时", [-2] = "真空报警", [1] = "极耳翻折", [2] = "极片圆角", [3] = "极片V角", [4] = "极片直角",
        [5] = "极片宽度", [6] = "极片高度", [7] = "涂布高度", [8] = "极片对角", [9] = "陶瓷边宽", [10] = "极耳宽度",
        [11] = "极耳高度", [12] = "极耳带料", [13] = "极耳肩宽", [14] = "无极片", [15] = "找边失败", [16] = "极片跑偏",
        [17] = "极片异物", [18] = "极片缺片", [19] = "极片接带", [255] = "其他异常"
    };

    private static readonly Dictionary<int, string> Rectify = new()
    {
        [-1] = "接收数据超时", [-2] = "真空报警", [1] = "找边失败", [2] = "首检极片直角NG", [3] = "极片圆角NG", [4] = "极片宽度NG",
        [5] = "极片高度NG", [6] = "极片对角线NG", [7] = "极耳尺寸NG", [8] = "极耳反向", [9] = "极耳翻折", [10] = "纠偏超限",
        [11] = "Mark点超限", [12] = "复检超限", [13] = "无极片", [14] = "放片超限", [15] = "极片状态不稳", [16] = "极片找边错位",
        [17] = "极片双张", [18] = "外物遮挡", [19] = "极片掉片", [20] = "复检极片直角NG", [255] = "其他异常"
    };

    private static readonly Dictionary<int, string> Align = new()
    {
        [-1] = "接收数据超时", [-2] = "真空报警", [1] = "极片角点X偏移超限", [2] = "极片角点Y偏移超限", [3] = "隔膜角点X偏移超限", [4] = "隔膜角点Y偏移超限",
        [5] = "白边角点偏移超限", [6] = "隔膜到极片间距X NG", [7] = "隔膜到极片间距Y NG", [8] = "极片到极片间距X NG", [9] = "极片到极片间距Y NG", [10] = "隔膜到白边间距 NG",
        [11] = "极片X方向整体对齐度NG", [12] = "极片Y方向整体对齐度NG", [13] = "隔膜X方向整体对齐度NG", [14] = "隔膜Y方向整体对齐度NG", [15] = "极片直角NG", [16] = "极片宽度NG",
        [17] = "极片高度NG", [18] = "极片翻折", [19] = "Mark点超限", [20] = "无极片", [21] = "极片掉片", [22] = "极片双张",
        [23] = "相邻同极性间距X NG", [24] = "相邻同极性间距Y NG", [255] = "其他异常"
    };
}
