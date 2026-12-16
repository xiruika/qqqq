using Contracts.Messages;

namespace Plugins.MES.Services;

/// <summary>缓存最近一次由业务消息提供的设备过程参数，供周期上传任务读取。</summary>
internal sealed class MesProcessDataStore
{
    private readonly object _gate = new();
    private ProcessDataParameterMessage[] _parameters = [];

    public void Update(ProcessDataSnapshotMessage message)
    {
        var copy = message.Parameters
            .Where(parameter => !string.IsNullOrWhiteSpace(parameter.ParamCode))
            .Select(parameter => new ProcessDataParameterMessage(
                parameter.ParamCode.Trim(),
                parameter.ParamValue ?? ""))
            .ToArray();
        lock (_gate)
            _parameters = copy;
    }

    public ProcessDataParameterMessage[] Snapshot()
    {
        lock (_gate)
            return _parameters.ToArray();
    }
}
