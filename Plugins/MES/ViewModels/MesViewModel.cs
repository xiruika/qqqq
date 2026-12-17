using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plugins.MES.Configuration;

namespace Plugins.MES.ViewModels;

public sealed partial class MesViewModel : ObservableObject
{
    private readonly MesPlugin _plugin;

    public ObservableCollection<MesEndpointViewModel> Endpoints { get; } = [];

    [ObservableProperty]
    private string _baseUrl = "";

    [ObservableProperty]
    private string _equipPcId = "";

    [ObservableProperty]
    private string _equipPcPassword = "";

    [ObservableProperty]
    private string _equipCode = "";

    [ObservableProperty]
    private string _timeoutMsText = "10000";

    [ObservableProperty]
    private bool _enabled = true;

    [ObservableProperty]
    private bool _heartbeatEnabled = true;

    [ObservableProperty]
    private string _heartbeatIntervalMsText = "10000";

    [ObservableProperty]
    private bool _processDataUploadEnabled = true;

    [ObservableProperty]
    private string _processDataUploadIntervalMsText = "5000";

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _errorMessage = "";

    public MesViewModel(
        MesPlugin plugin,
        MesConfiguration configuration,
        string? startupNotice)
    {
        _plugin = plugin;
        Apply(configuration);
        StatusMessage = startupNotice ?? "";
    }

    [RelayCommand]
    private void Save()
    {
        ErrorMessage = "";
        try
        {
            var configuration = BuildConfiguration(requireCredentials: true);
            _plugin.SaveConfiguration(configuration);
            Apply(configuration);
            StatusMessage = "MES 配置已保存。";
        }
        catch (Exception exception)
        {
            StatusMessage = "";
            ErrorMessage = exception.Message;
        }
    }

    [RelayCommand]
    private void Reload()
    {
        ErrorMessage = "";
        try
        {
            var (configuration, notice) = _plugin.ReloadConfiguration();
            Apply(configuration);
            StatusMessage = notice ?? "MES 配置已重新加载。";
        }
        catch (Exception exception)
        {
            StatusMessage = "";
            ErrorMessage = exception.Message;
        }
    }

    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        ErrorMessage = "";
        try
        {
            var configuration = BuildConfiguration(requireCredentials: false);
            if (string.IsNullOrWhiteSpace(configuration.BaseUrl))
            {
                StatusMessage = "";
                ErrorMessage = "未配置 MES 服务地址，请先填写配置后再测试连接。";
                return;
            }

            StatusMessage = "正在测试 MES 服务连接...";
            var result = await _plugin.TestConnectionAsync(configuration, CancellationToken.None);
            if (result.Success)
            {
                StatusMessage = result.Message;
            }
            else
            {
                StatusMessage = "";
                ErrorMessage = result.Message;
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "";
            ErrorMessage = "连接测试已取消。";
        }
        catch (Exception exception)
        {
            StatusMessage = "";
            ErrorMessage = exception.Message;
        }
    }

    private void Apply(MesConfiguration configuration)
    {
        BaseUrl = configuration.BaseUrl;
        EquipPcId = configuration.EquipPcId;
        EquipPcPassword = configuration.EquipPcPassword;
        EquipCode = configuration.EquipCode;
        TimeoutMsText = configuration.TimeoutMs.ToString(CultureInfo.InvariantCulture);
        Enabled = configuration.Enabled;
        HeartbeatEnabled = configuration.HeartbeatEnabled;
        HeartbeatIntervalMsText = configuration.HeartbeatIntervalMs.ToString(CultureInfo.InvariantCulture);
        ProcessDataUploadEnabled = configuration.ProcessDataUploadEnabled;
        ProcessDataUploadIntervalMsText = configuration.ProcessDataUploadIntervalMs.ToString(CultureInfo.InvariantCulture);
        Endpoints.Clear();
        foreach (var interfaceName in MesConfiguration.EndpointNames)
            Endpoints.Add(new MesEndpointViewModel(interfaceName, configuration.GetEndpointPath(interfaceName)));
    }

    private MesConfiguration BuildConfiguration(bool requireCredentials)
    {
        var configuration = new MesConfiguration
        {
            BaseUrl = BaseUrl.Trim(),
            EquipPcId = EquipPcId.Trim(),
            EquipPcPassword = EquipPcPassword,
            EquipCode = EquipCode.Trim(),
            TimeoutMs = ParseInterval(TimeoutMsText, "请求超时时间"),
            Enabled = Enabled,
            HeartbeatEnabled = HeartbeatEnabled,
            HeartbeatIntervalMs = ParseInterval(HeartbeatIntervalMsText, "Heartbeat 周期"),
            ProcessDataUploadEnabled = ProcessDataUploadEnabled,
            ProcessDataUploadIntervalMs = ParseInterval(ProcessDataUploadIntervalMsText, "过程参数上传周期"),
            Endpoints = Endpoints.ToDictionary(
                endpoint => endpoint.Name,
                endpoint => endpoint.Path.Trim(),
                StringComparer.Ordinal)
        };
        configuration.Validate(requireCredentials);
        return configuration;
    }

    private static int ParseInterval(string text, string name)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new InvalidDataException($"{name}必须是整数（毫秒）。");
        return value;
    }
}

public sealed partial class MesEndpointViewModel : ObservableObject
{
    public MesEndpointViewModel(string name, string path)
    {
        Name = name;
        Path = path;
    }

    public string Name { get; }

    [ObservableProperty]
    private string _path = "";
}
