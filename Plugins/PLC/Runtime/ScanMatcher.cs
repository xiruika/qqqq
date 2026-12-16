namespace Plugins.PLC;

internal sealed class ScanMatcher
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private readonly List<ScanRequested> _signals = [];
    private readonly List<(int DeviceId, string Barcode, DateTimeOffset At)> _codes = [];
    private readonly object _gate = new();

    public int Pending => _signals.Count;

    public void Submit(ScanRequested signal) => _signals.Add(signal);

    public void Submit(int deviceId, string barcode, DateTimeOffset at)
    {
        lock (_gate)
            _codes.Add((deviceId, barcode, at));
    }

    public void Match(DateTimeOffset now, Func<int, PlcScanType, PlcUnit?> find,
        Action<PlcUnit> timedOut, Action<ScanMatched> matched)
    {
        for (var index = 0; index < _signals.Count; index++)
        {
            var signal = _signals[index];
            if (now - signal.At > Timeout)
            {
                _signals.RemoveAt(index--);
                if (find(signal.DeviceId, signal.ScanType) is { } unit)
                    timedOut(unit);
            }
        }

        lock (_gate)
        {
            _codes.RemoveAll(code => now - code.At >= Timeout);
            for (var index = 0; index < _signals.Count; index++)
            {
                var signal = _signals[index];
                var unit = find(signal.DeviceId, signal.ScanType);
                if (unit == null)
                    continue;

                // Keep the oldest barcode for each device first, including when it arrived before a PLC signal.
                var candidateIndex = _codes.FindIndex(code => code.DeviceId == signal.DeviceId);
                if (candidateIndex < 0)
                    continue;

                var candidate = _codes[candidateIndex];
                _codes.RemoveAt(candidateIndex);
                if (!IsValid(candidate.Barcode, unit.Config.Number("CodeLength"), signal.ScanType))
                    continue;

                _signals.RemoveAt(index--);
                matched(new ScanMatched(unit.Id, now, signal.DeviceId, signal.ScanType, candidate.Barcode));
            }
        }
    }

    private static bool IsValid(string code, int minimum, PlcScanType type)
    {
        if (code.Length == 0 || code.Length < minimum)
            return false;
        if (type <= PlcScanType.None)
            return true;
        return type is PlcScanType.AnoOrder or PlcScanType.CatOrder
            ? char.IsLetter(code[^1])
            : char.IsDigit(code[^1]);
    }
}
