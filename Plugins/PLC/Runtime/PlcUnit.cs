using System.Globalization;
using global::PLC;

namespace Plugins.PLC;

internal sealed class PlcUnit
{
    private static long _nextTriggerId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private readonly Dictionary<string, AddrInfo> _addresses;
    private DateTimeOffset _lastTrigger = DateTimeOffset.MinValue;

    public PlcUnit(UnitConfiguration configuration, EPLCType protocol)
    {
        Config = configuration;
        _addresses = configuration.Points.Where(pair => pair.Value.IsConfigured)
            .ToDictionary(pair => pair.Key, pair => pair.Value.CreateAddress(protocol));
    }

    public UnitConfiguration Config { get; }
    public Guid Id => Config.Id;
    public PlcUnitKind Kind => Config.Kind;
    public bool Enabled => Config.Enabled;
    public string Name => Config.Name;
    public int DeviceId => Config.Number("DeviceID");
    public int OrderId => Config.Number("OrderID");
    public PlcScanType ScanType => (PlcScanType)Config.Number("ScanType");

    public bool Poll(PlcCycle io) => Kind switch
    {
        PlcUnitKind.HeartBeat => Heartbeat(io),
        PlcUnitKind.AcqSignal => Acquisition(io),
        PlcUnitKind.ScanSignal => MaterialScan(io),
        PlcUnitKind.LimitVerify => Verify(io),
        PlcUnitKind.CompInstall => Component(io),
        PlcUnitKind.UnloadReport => StandaloneUnload(io, PlcMaterialAction.Unload, "Address_Unload", "IsResetUnload", "Address_Qty"),
        PlcUnitKind.CompRemoval => StandaloneUnload(io, PlcMaterialAction.Remove, "Address_Removal", "IsResetRemoval", "Address_State"),
        PlcUnitKind.EquipState => ReadState(io),
        PlcUnitKind.ReadMData => ReadProduction(io),
        PlcUnitKind.CodeReplace => ReadCellExit(io),
        _ => true
    };

    public bool WriteBack(PlcCycle io, string result, string[]? data) => Kind switch
    {
        PlcUnitKind.AcqSignal => WriteAcquisition(io, result, data),
        PlcUnitKind.ScanSignal => WriteMaterial(io, result, data),
        PlcUnitKind.LimitVerify => WritePermission(io, result, data),
        PlcUnitKind.CompInstall => WriteComponent(io, result, data),
        PlcUnitKind.UnloadReport => WriteIf(io, "IsSendUnloadResult", "Address_UnloadResult", result),
        PlcUnitKind.CompRemoval => WriteIf(io, "IsSendRemovalResult", "Address_RemovalResult", result),
        PlcUnitKind.ObtainProcPar => WriteParameters(io, data),
        PlcUnitKind.CodeReplace => Write(io, "Addr_ReadFinishFlag", result),
        _ => false
    };

    private bool Heartbeat(PlcCycle io)
    {
        if (!Has("Address_Send") || (io.Now - _lastTrigger).TotalMilliseconds <= Config.Number("CycleTime"))
            return true;

        _lastTrigger = io.Now;
        return Write(io, "Address_Send", "1");
    }

    private bool Acquisition(PlcCycle io)
    {
        if (!Triggered(io, "Address_Acq", out var ok))
            return ok;

        if (!Reset(io, "Address_Acq"))
            return false;
        io.Publish(new DeviceOrder(Id, io.Now, DeviceId, OrderId, Interlocked.Increment(ref _nextTriggerId)));
        return true;
    }

    private bool Scan(PlcCycle io)
    {
        if (!Triggered(io, "Address_Acq", out var ok))
            return ok;

        if (!Reset(io, "Address_Acq"))
            return false;
        if (PassFilter(io))
            io.Publish(new ScanRequested(Id, io.Now, DeviceId, ScanType));
        return true;
    }

    private bool MaterialScan(PlcCycle io)
    {
        var scanOk = Scan(io);
        if (!Triggered(io, "Address_Unload", out var ok))
            return scanOk && ok;

        if (!ReadPair(io, "Address_UnloadCode", "Address_UnloadQty", out var barcode, out var quantity) ||
            !decimal.TryParse(quantity, CultureInfo.InvariantCulture, out var amount))
            return false;
        if (!Reset(io, "Address_Unload"))
            return false;
        io.Publish(new PlcMaterialReport(Id, io.Now, ScanType, PlcMaterialAction.Unload,
            barcode, (amount / 100).ToString(CultureInfo.InvariantCulture)));
        return scanOk;
    }

    private bool Verify(PlcCycle io)
    {
        var verify = Triggered(io, "Address_Verify", out var verifyOk);
        if (verify)
        {
            verifyOk = false;
            if (ReadFirst(io, "Address_UserID") is string account && Write(io, "Address_Verify", "0"))
                verifyOk = account.Length > Config.Number("ID_MaxLength")
                    ? Write(io, "Address_Result", "3")
                    : PublishPermission(io, account);
        }

        var logout = Triggered(io, "Address_Logout", out var logoutOk);
        if (logout)
            logoutOk = Write(io, "Address_Logout", "0") && WritePermission(io, "1", ["-1", "未登录"]);
        return verifyOk && logoutOk;
    }

    private bool PublishPermission(PlcCycle io, string account)
    {
        io.Publish(new PermissionRequested(Id, io.Now, account));
        return true;
    }

    private bool Component(PlcCycle io)
    {
        var scanOk = Scan(io);
        var installOk = true;
        if (Has("Address_ComponentCode") && Triggered(io, "Address_Install", out installOk))
        {
            if (!Read(io, "Address_ComponentCode", out var barcodeValues))
                installOk = false;
            else if (!Reset(io, "Address_Install"))
                installOk = false;
            else if (PassFilter(io))
            {
                var barcode = PlcCycle.AsText(barcodeValues[0]);
                if (barcode.Length > 0 && barcode.Length >= Config.Number("CodeLength"))
                    io.Publish(new ComponentInstallRequested(Id, io.Now, ScanType, barcode));
                else
                    installOk = false;
            }
        }

        var removal = Triggered(io, "Address_Removal", out var removalOk);
        if (removal)
        {
            removalOk = ReadPair(io, "Address_RemovalCode", "Address_RemovalState", out var barcode, out var state)
                && Reset(io, "Address_Removal");
            if (removalOk)
                io.Publish(new PlcMaterialReport(Id, io.Now, ScanType, PlcMaterialAction.Remove, barcode, state));
        }

        if (io.UsageSince.TryGetValue(ScanType, out var since) &&
            (io.Now - since).TotalSeconds > io.Settings.UploadToolUsageTimeSpan)
        {
            io.UsageSince[ScanType] = io.Now;
            if (ReadPair(io, "Address_RemovalCode", "Address_RemovalQty", out var barcode, out var quantity))
            {
                Write(io, "Address_RemovalQty", "0");
                io.Publish(new PlcMaterialReport(Id, io.Now, ScanType, PlcMaterialAction.ToolUsage, barcode, quantity));
            }
        }
        return scanOk && installOk && removalOk;
    }

    private bool StandaloneUnload(PlcCycle io, PlcMaterialAction action, string trigger, string reset, string quantity)
    {
        if (!Triggered(io, trigger, out var ok))
            return ok;

        if (!ReadPair(io, "Address_Code", quantity, out var barcode, out var amount))
            return false;
        var type = ReadFirst(io, "Address_FeedType");
        if (!int.TryParse(PlcCycle.AsText(type), CultureInfo.InvariantCulture, out var scanType))
            return false;
        if (!Reset(io, trigger, reset))
            return false;
        io.Publish(new PlcMaterialReport(Id, io.Now, (PlcScanType)scanType, action, barcode, amount));
        return true;
    }

    private bool ReadState(PlcCycle io)
    {
        if (!TryState(ReadFirst(io, "Addr_EquipState"), out var state))
            return false;

        if (io.LastState != state || io.StateStart == default)
            io.StateStart = io.Now;
        if (io.LastState != state || (io.Now - io.LastStateReport).TotalSeconds > io.Settings.UploadStateTimeSpan)
        {
            io.LastState = state;
            io.LastStateReport = io.Now;
            io.Publish(new EquipmentState(Id, io.Now, state, io.StateStart));
        }
        return true;
    }

    private bool ReadProduction(PlcCycle io)
    {
        if (!Has("Addr_ReadIntData") || !Has("Addr_ReadStrData"))
            return true;
        if (!Triggered(io, "Addr_TriggerReadData", out var ok))
            return ok;

        var kind = (PlcDataKind)Config.Number("DataType");
        if (!Read(io, "Addr_ReadIntData", out var numbers) || !Read(io, "Addr_ReadStrData", out var strings))
            return false;
        var data = strings.Concat(numbers).Select(PlcCycle.AsText).ToArray();
        data[0] = io.Settings.MachineNo;
        if (!Reset(io, "Addr_TriggerReadData", value: "2"))
            return false;
        io.Publish(new ProductionData(Id, io.Now, kind, Array.AsReadOnly(data), io.Settings.IsSaveData));
        return true;
    }

    private static readonly string[] CellDetails =
        ["Addr_CodeScanTime", "Addr_MaterialCode", "Addr_MaterialUseQty", "Addr_MaterialUseUp", "Addr_BatteryNGType"];

    private bool ReadCellExit(PlcCycle io)
    {
        if (!Has("Addr_ReadCodeData") || !Has("Addr_ReadNumData"))
            return true;
        if (!Triggered(io, "Addr_TriggerReadData", out var ok))
            return ok;
        if (!Read(io, "Addr_ReadCodeData", out var barcode) ||
            !Read(io, "Addr_ReadNumData", out var internalCode))
            return false;

        var materials = new List<MaterialConsumption>();
        string? scanTime = null;
        string? ngType = null;
        if (CellDetails.All(Has))
        {
            var blocks = new List<object[]>();
            foreach (var field in CellDetails)
            {
                if (!Read(io, field, out var values))
                    return false;
                blocks.Add(values);
            }

            scanTime = PlcCycle.AsText(blocks[0][0]);
            ngType = PlcCycle.AsText(blocks[4][0]);
            if (blocks[1].Length == blocks[2].Length && blocks[1].Length == blocks[3].Length)
            {
                for (var i = 0; i < blocks[1].Length; i++)
                {
                    var code = PlcCycle.AsText(blocks[1][i]);
                    var usedUp = PlcCycle.AsText(blocks[3][i]);
                    if (code.Length > 0 && usedUp.Length > 0 &&
                        decimal.TryParse(PlcCycle.AsText(blocks[2][i]), CultureInfo.InvariantCulture, out var quantity))
                        materials.Add(new MaterialConsumption(code, quantity / 100, usedUp));
                }
            }
        }

        if (!Reset(io, "Addr_TriggerReadData"))
            return false;
        io.Publish(new CellExit(Id, io.Now, Guid.NewGuid(), PlcCycle.AsText(barcode[0]), PlcCycle.AsText(internalCode[0]),
            scanTime, ngType, materials.AsReadOnly()));
        return true;
    }

    private bool WriteAcquisition(PlcCycle io, string result, string[]? data)
    {
        var ok = true;
        if (result == "1" && Config.Flag("IsSendData"))
        {
            ok = data is { Length: > 0 };
            if (data is { Length: > 0 })
            {
                var indexes = Config.Value("DataProcessMode").Split(',');
                var mode = Array.ConvertAll(indexes, item =>
                    int.TryParse(item, CultureInfo.InvariantCulture, out var position) ? position : -1);
                if (Config.Flag("IsDataProcess") && mode.All(index => index >= 0))
                {
                    var values = data[0].Split(',');
                    ok = mode.All(index => index < values.Length) &&
                        Write(io, "Address_Data", string.Join(',', mode.Select(index => values[index])));
                }
                else
                {
                    ok = Write(io, "Address_Data", data[0].Replace(';', ','));
                    var length = Config.Number("DataLength");
                    if (length > 0 && data[0].Length != length)
                        result = "2";
                }
            }
        }

        return WriteIf(io, "IsSendResult", "Address_Result", ok ? result : "2") && ok;
    }

    private bool WriteMaterial(PlcCycle io, string result, string[]? data)
    {
        if (data == null)
            return WriteIf(io, "IsSendUnloadResult", "Address_UnloadResult", result);

        if (result == "1")
        {
            var sendData = Config.Flag("IsSendData");
            var sendQty = Config.Flag("IsSendQty");
            if ((sendData && data.Length < 1) || (sendQty && data.Length < 2))
                return false;
            if (sendData && !Write(io, "Address_Data", data[0]))
                return false;
            if (sendQty && !Write(io, "Address_Qty", data[1]))
                return false;
        }
        return WriteIf(io, "IsSendResult", "Address_Result", result);
    }

    private bool WritePermission(PlcCycle io, string result, string[]? data)
    {
        var ok = true;
        if (result == "1")
        {
            if (Config.Flag("IsSendLimit"))
                ok = data is { Length: >= 2 } && Write(io, "Address_Limit", data[0]);
            if (Config.Flag("IsSendUserName"))
                ok = (data is { Length: >= 2 } && Write(io, "Address_UserName", data[1])) && ok;
        }
        return WriteIf(io, "IsSendResult", "Address_Result", ok ? result : "2") && ok;
    }

    private bool WriteComponent(PlcCycle io, string result, string[]? data)
    {
        if (data == null)
            return WriteIf(io, "IsSendRemovalResult", "Address_RemovalResult", result);

        var ok = true;
        if (result == "1" && Config.Flag("IsSendQty"))
        {
            ok = data.Length >= 3;
            if (ok)
            {
                foreach (var (field, index) in new[] { ("Address_MaxQty", 0), ("Address_AlertQty", 1), ("Address_UsedQty", 2) })
                {
                    if (Has(field))
                        ok = Write(io, field, data[index]) && ok;
                }
            }
        }

        if (result == "1" && ok && Config.Flag("IsSendCode"))
            ok = data.Length >= 4 && Write(io, "Address_Data", data[3]);
        if (ok)
            ok = WriteIf(io, "IsSendInstallResult", "Address_InstallResult", result);
        else
            WriteIf(io, "IsSendInstallResult", "Address_InstallResult", "2");
        if (result == "1")
        {
            if (Has("Address_ComponentCode"))
                Write(io, "Address_ComponentCode", "");
            io.UsageSince.TryAdd(ScanType, io.Now);
        }
        return ok;
    }

    private bool WriteParameters(PlcCycle io, string[]? data)
    {
        if (!io.Settings.EnableObtainParam || data is not { Length: > 0 } ||
            !_addresses.TryGetValue("Address_ObtainPar", out var address))
            return false;

        if (address is AddrInfo_OMRON_EIP eip &&
            PointConfiguration.CountEipLabels(eip) != data.Length)
            return false;
        return io.Write(address, string.Join(',', data));
    }

    private bool ReadPair(PlcCycle io, string first, string second, out string left, out string right)
    {
        var firstValue = ReadFirst(io, first);
        var secondValue = ReadFirst(io, second);
        left = PlcCycle.AsText(firstValue);
        right = PlcCycle.AsText(secondValue);
        return firstValue != null && secondValue != null;
    }

    private bool PassFilter(PlcCycle io)
    {
        if ((io.Now - _lastTrigger).TotalMilliseconds <= Config.Number("FoolProofTime"))
            return false;
        _lastTrigger = io.Now;
        return true;
    }

    private bool Has(string name) => _addresses.ContainsKey(name);

    private bool Read(PlcCycle io, string name, out object[] values)
    {
        if (_addresses.TryGetValue(name, out var address))
            return io.Read(address, out values);
        values = [];
        return false;
    }

    private object? ReadFirst(PlcCycle io, string name) =>
        Read(io, name, out var values) ? values[0] : null;

    private bool Triggered(PlcCycle io, string name, out bool success)
    {
        success = !Has(name);
        if (success)
            return false;

        success = TryState(ReadFirst(io, name), out var state);
        return success && state == 1;
    }

    private static bool TryState(object? value, out int state)
    {
        // Some library protocols return byte for a coil and short for a WORD.
        switch (value)
        {
            case int integer: state = integer; return true;
            case byte integer: state = integer; return true;
            case sbyte integer: state = integer; return true;
            case short integer: state = integer; return true;
            case ushort integer: state = integer; return true;
            case uint integer when integer <= int.MaxValue: state = (int)integer; return true;
            case long integer when integer is >= int.MinValue and <= int.MaxValue: state = (int)integer; return true;
            case ulong integer when integer <= int.MaxValue: state = (int)integer; return true;
            case bool bit: state = bit ? 1 : 0; return true;
            default: state = 0; return false;
        }
    }

    private bool Reset(PlcCycle io, string name, string flag = "IsReset", string value = "0") =>
        !Config.Flag(flag) || Write(io, name, value);

    private bool Write(PlcCycle io, string name, string value) =>
        _addresses.TryGetValue(name, out var address) && io.Write(address, value);

    private bool WriteIf(PlcCycle io, string flag, string name, string value) =>
        !Config.Flag(flag) || Write(io, name, value);
}
