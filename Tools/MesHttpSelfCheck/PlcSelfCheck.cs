using System.IO;
using Contracts;
using global::PLC;
using Plugins.BatteryStatistics;
using Plugins.PLC;

internal static class PlcSelfCheck
{
    public static void RunAll(List<string> failures)
    {
        TestDataLength(failures);
        TestReadFailureKeepsTrigger(failures);
        TestPermissionWriteFailure(failures);
        TestMaterialSingleValue(failures);
        TestComponentPartialWrite(failures);
        TestScanTypeValidation(failures);
        TestStatisticsStore(failures);
    }

    private static void TestDataLength(List<string> failures)
    {
        var (unit, client, cycle) = Create(
            PlcUnitKind.AcqSignal,
            c =>
            {
                c.Parameters["IsSendData"] = "true";
                c.Parameters["IsSendResult"] = "true";
                c.Parameters["DataLength"] = "0";
            },
            "Address_Data", "Address_Result");

        var ok = unit.WriteBack(cycle, "1", ["ABC"]);
        Check(failures, ok && HasWrite(client, "Address_Data", "ABC") && HasWrite(client, "Address_Result", "1") &&
              !HasWrite(client, "Address_Result", "2"),
            "DataLength=0 must not turn a non-empty scanner success into NG.");
    }

    private static void TestReadFailureKeepsTrigger(List<string> failures)
    {
        var (unit, client, cycle) = Create(
            PlcUnitKind.ReadMData,
            c => c.Parameters["IsReset"] = "true",
            "Addr_TriggerReadData", "Addr_ReadIntData", "Addr_ReadStrData");
        client.SetRead("Addr_TriggerReadData", 1);
        client.FailRead("Addr_ReadIntData");
        client.SetRead("Addr_ReadStrData", "A");

        var ok = unit.Poll(cycle);
        Check(failures, !ok && !client.Writes.Any(write => write.Label == "Addr_TriggerReadData"),
            "A failed production read must leave the PLC trigger set.");

        var (cellUnit, cellClient, cellCycle) = Create(
            PlcUnitKind.CodeReplace,
            c => c.Parameters["IsReset"] = "true",
            "Addr_TriggerReadData", "Addr_ReadCodeData", "Addr_ReadNumData");
        cellClient.SetRead("Addr_TriggerReadData", 1);
        cellClient.FailRead("Addr_ReadCodeData");
        cellClient.SetRead("Addr_ReadNumData", "INTERNAL");

        var cellOk = cellUnit.Poll(cellCycle);
        Check(failures, !cellOk && !cellClient.Writes.Any(write => write.Label == "Addr_TriggerReadData"),
            "A failed cell-exit read must leave the PLC trigger set.");
    }

    private static void TestPermissionWriteFailure(List<string> failures)
    {
        var (unit, client, cycle) = Create(
            PlcUnitKind.LimitVerify,
            c =>
            {
                c.Parameters["IsSendResult"] = "true";
                c.Parameters["IsSendLimit"] = "true";
                c.Parameters["IsSendUserName"] = "false";
            },
            "Address_Limit", "Address_Result");
        client.FailWrite("Address_Limit");

        var ok = unit.WriteBack(cycle, "1", ["LIMIT", "USER"]);
        Check(failures, !ok && HasWrite(client, "Address_Result", "2") &&
              !HasWrite(client, "Address_Result", "1"),
            "A failed permission write must report failure result 2 to the PLC.");
    }

    private static void TestMaterialSingleValue(List<string> failures)
    {
        var (unit, client, cycle) = Create(
            PlcUnitKind.ScanSignal,
            c =>
            {
                c.Parameters["IsSendData"] = "true";
                c.Parameters["IsSendQty"] = "false";
                c.Parameters["IsSendResult"] = "true";
            },
            "Address_Data", "Address_Result");

        var ok = unit.WriteBack(cycle, "1", ["CODE"]);
        Check(failures, ok && HasWrite(client, "Address_Data", "CODE") && HasWrite(client, "Address_Result", "1"),
            "A one-value material result must be written when quantity is disabled.");
    }

    private static void TestComponentPartialWrite(List<string> failures)
    {
        var (unit, client, cycle) = Create(
            PlcUnitKind.CompInstall,
            c =>
            {
                c.Parameters["IsSendQty"] = "true";
                c.Parameters["IsSendInstallResult"] = "true";
                c.Parameters["IsSendCode"] = "false";
            },
            "Address_MaxQty", "Address_AlertQty", "Address_UsedQty", "Address_InstallResult");
        client.FailWrite("Address_MaxQty");

        var ok = unit.WriteBack(cycle, "1", ["1", "2", "3"]);
        Check(failures, !ok && HasWrite(client, "Address_InstallResult", "2") &&
              !HasWrite(client, "Address_InstallResult", "1"),
            "A failed component quantity write must report failure result 2.");
    }

    private static void TestScanTypeValidation(List<string> failures)
    {
        var configuration = new PlcConfiguration();
        var first = UnitCatalog.Get(PlcUnitKind.CompInstall).Create();
        first.Parameters["ScanType"] = "-2";
        var second = UnitCatalog.Get(PlcUnitKind.CompInstall).Create();
        second.Parameters["ScanType"] = "-2";
        configuration.Signal.Units.Add(first);
        configuration.Signal.Units.Add(second);

        var rejected = false;
        try
        {
            configuration.ValidateAndFillDefaults();
        }
        catch (InvalidDataException exception)
        {
            rejected = exception.Message.Contains("扫码类型");
        }

        Check(failures, rejected, "Duplicate CompInstall ScanType must be rejected.");
    }

    private static void TestStatisticsStore(List<string> failures)
    {
        var directory = Path.Combine(Path.GetTempPath(), "plc-selfcheck-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var diagnostics = new List<string>();
            var store = new StatisticsStore(directory, (message, _) => diagnostics.Add(message));
            var morning = new DateTimeOffset(DateTime.Today.AddHours(10));
            var evening = new DateTimeOffset(DateTime.Today.AddHours(22));
            var early = new DateTimeOffset(DateTime.Today.AddHours(2));
            var first = new StatisticsRecord(Guid.NewGuid(), morning, "C", "B1", false);
            var second = new StatisticsRecord(Guid.NewGuid(), evening, "D", "B2", true);
            var third = new StatisticsRecord(Guid.NewGuid(), early, "E", "B3", false);

            Check(failures, store.Append(first) && store.Append(second) && store.Append(third),
                "StatisticsStore.Append must accept new records.");
            Check(failures, !store.Append(first),
                "StatisticsStore.Append must reject duplicate RequestId.");

            var today = StatisticsStore.GetProductionDate(morning);
            var yesterday = StatisticsStore.GetProductionDate(early);
            Check(failures, store.Query(today, 0).Count == 2 &&
                  store.Query(today, 1).Count == 1 && store.Query(today, 2).Count == 1,
                "StatisticsStore.Query returned wrong counts for today.");
            Check(failures, store.Query(yesterday, 0).Count == 1 && store.Query(yesterday, 2).Count == 1,
                "StatisticsStore.Query returned wrong counts for the night-shift date.");

            var reloaded = new StatisticsStore(directory, (message, _) => diagnostics.Add(message));
            Check(failures, reloaded.Query(today, 0).Count == 2,
                "StatisticsStore.Query did not reload records from disk.");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    private static (PlcUnit Unit, FakeClient Client, PlcCycle Cycle) Create(
        PlcUnitKind kind,
        Action<UnitConfiguration> configure,
        params string[] pointNames)
    {
        var configuration = UnitCatalog.Get(kind).Create();
        configure(configuration);
        foreach (var pointName in pointNames)
            configuration.Points[pointName] = new PointConfiguration { AddrLabel = pointName };

        var client = new FakeClient();
        var cycle = new PlcCycle(client, new NoopLogger(), _ => { })
        {
            Settings = new PlcConfiguration { MachineNo = "M", IsSaveData = false },
            Now = DateTimeOffset.UtcNow
        };
        return (new PlcUnit(configuration, EPLCType.OMRON_EIP), client, cycle);
    }

    private static bool HasWrite(FakeClient client, string label, string value) =>
        client.Writes.Any(write => write.Label == label && write.Value == value);

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
            failures.Add(message);
    }

    private sealed class FakeClient : IPlcClient
    {
        private readonly Dictionary<string, object[]> _reads = new();
        private readonly HashSet<string> _failedReads = new();
        private readonly HashSet<string> _failedWrites = new();

        public List<(string Label, string Value)> Writes { get; } = [];
        public bool Connected => true;
        public string Diagnostics => "";
        public bool Connect() => true;
        public bool Reconnect() => true;
        public void Dispose() { }

        public void SetRead(string label, params object[] values) => _reads[label] = values;
        public void FailRead(string label) => _failedReads.Add(label);
        public void FailWrite(string label) => _failedWrites.Add(label);

        public bool Read(AddrInfo address, out object[] values)
        {
            if (!_failedReads.Contains(address.AddrLabel) &&
                _reads.TryGetValue(address.AddrLabel, out var found))
            {
                values = found;
                return true;
            }

            values = [];
            return false;
        }

        public bool Write(AddrInfo address, string value)
        {
            Writes.Add((address.AddrLabel, value));
            return !_failedWrites.Contains(address.AddrLabel);
        }
    }

    private sealed class NoopLogger : IPluginLogger
    {
        public void Debug(string message) { }
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}

namespace Plugins.PLC
{
    internal interface IPlcClient : IDisposable
    {
        bool Connected { get; }
        string Diagnostics { get; }
        bool Connect();
        bool Reconnect();
        bool Read(AddrInfo address, out object[] values);
        bool Write(AddrInfo address, string value);
    }
}
