using System.Globalization;
using Contracts.Messages;
using Plugins.MES.Configuration;
using Plugins.MES.Models.Api;

namespace Plugins.MES.Services;

internal static class MesRequestFactory
{
    public static void ApplyUploadHeader(
        MesUploadRequestBase request,
        MesConfiguration configuration,
        DateTimeOffset uploadTime)
    {
        request.EquipPC_ID = configuration.EquipPcId;
        request.EquipPC_Password = configuration.EquipPcPassword;
        request.Equip_Code = configuration.EquipCode;
        request.Upload_Time = FormatTime(uploadTime);
    }

    public static HeartbeatRequest CreateHeartbeat(MesConfiguration configuration, bool isOnline) =>
        Fill(new HeartbeatRequest { Is_Online = isOnline }, configuration, DateTimeOffset.Now);

    public static StateAndStopReasonUploadRequest CreateStateUpload(
        MesConfiguration configuration,
        int state,
        DateTimeOffset startTime) =>
        Fill(new StateAndStopReasonUploadRequest
        {
            Status = state,
            Start_Time = FormatTime(startTime)
        }, configuration, DateTimeOffset.Now);

    public static AlarmUploadRequest CreateAlarmUpload(
        MesConfiguration configuration,
        string alarmCode,
        int alarmValue,
        DateTimeOffset startTime) =>
        Fill(new AlarmUploadRequest
        {
            Alarm_List =
            [
                new AlarmUploadItem
                {
                    Alarm_Value = alarmValue,
                    Alarm_Code = alarmCode,
                    Start_Time = FormatTime(startTime)
                }
            ]
        }, configuration, DateTimeOffset.Now);

    public static ProcessDataUploadRequest CreateProcessDataUpload(
        MesConfiguration configuration,
        IEnumerable<ProcessDataParameterMessage> parameters) =>
        Fill(new ProcessDataUploadRequest
        {
            Param_List = parameters
                .Select(parameter => new ProcessDataUploadParam
                {
                    Param_Code = parameter.ParamCode,
                    Param_Value = parameter.ParamValue
                })
                .ToList()
        }, configuration, DateTimeOffset.Now);

    public static File_PathUploadRequest CreateFileUpload(
        MesConfiguration configuration,
        string wipCode,
        int passed,
        string filePath,
        string fileName,
        DateTimeOffset collectTime) =>
        Fill(new File_PathUploadRequest
        {
            Product_List =
            [
                new File_PathUploadProduct
                {
                    Wip_Code = wipCode,
                    Passed = passed,
                    File_Path = filePath,
                    File_Name = fileName,
                    Collect_Time = FormatTime(collectTime)
                }
            ]
        }, configuration, DateTimeOffset.Now);

    public static string FormatTime(DateTimeOffset value) =>
        value.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static T Fill<T>(T request, MesConfiguration configuration, DateTimeOffset uploadTime)
        where T : MesUploadRequestBase
    {
        ApplyUploadHeader(request, configuration, uploadTime);
        return request;
    }
}
