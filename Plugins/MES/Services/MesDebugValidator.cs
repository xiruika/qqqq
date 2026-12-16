using System.Globalization;
using Plugins.MES.Models.Api;

namespace Plugins.MES.Services;

/// <summary>
/// 调试模式下针对上传类接口的字段校验。生产模式不调用本校验，具体业务规则仍以 MES 返回为准。
/// </summary>
internal static class MesDebugValidator
{
    public static IReadOnlyList<string> ValidateUpload(object request)
    {
        if (request is not MesUploadRequestBase upload)
            return [];

        var errors = new List<string>();
        RequireText(errors, "EquipPC_ID", upload.EquipPC_ID);
        RequireText(errors, "EquipPC_Password", upload.EquipPC_Password);
        RequireText(errors, "Equip_Code", upload.Equip_Code);
        RequireText(errors, "Upload_Time", upload.Upload_Time);

        switch (request)
        {
            case HeartbeatRequest value:
                RequireNotNull(errors, "Is_Online", value.Is_Online);
                break;

            case StateAndStopReasonUploadRequest value:
                RequireNotNull(errors, "Status", value.Status);
                RequireText(errors, "Start_Time", value.Start_Time);
                break;

            case AlarmUploadRequest value:
                if (RequireList(errors, "Alarm_List", value.Alarm_List))
                {
                    for (var index = 0; index < value.Alarm_List.Count; index++)
                    {
                        var item = value.Alarm_List[index];
                        var prefix = $"Alarm_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireZeroOrOne(errors, $"{prefix}.Alarm_Value", item.Alarm_Value);
                        RequireText(errors, $"{prefix}.Alarm_Code", item.Alarm_Code);
                        RequireText(errors, $"{prefix}.Start_Time", item.Start_Time);
                    }
                }
                break;

            case ProcessDataUploadRequest value:
                if (RequireList(errors, "Param_List", value.Param_List))
                {
                    for (var index = 0; index < value.Param_List.Count; index++)
                    {
                        var item = value.Param_List[index];
                        var prefix = $"Param_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Param_Code", item.Param_Code);
                        RequireText(errors, $"{prefix}.Param_Value", item.Param_Value);
                    }
                }
                break;

            case ToolingUsageUploadRequest value:
                RequireText(errors, "Start_Time", value.Start_Time);
                if (RequireList(errors, "Tooling_List", value.Tooling_List))
                {
                    for (var index = 0; index < value.Tooling_List.Count; index++)
                    {
                        var item = value.Tooling_List[index];
                        var prefix = $"Tooling_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Tooling_Location", item.Tooling_Location);
                        RequireNotNull(errors, $"{prefix}.Usage", item.Usage);
                    }
                }
                break;

            case File_PathUploadRequest value:
                if (RequireList(errors, "Product_List", value.Product_List))
                {
                    for (var index = 0; index < value.Product_List.Count; index++)
                    {
                        var item = value.Product_List[index];
                        var prefix = $"Product_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Wip_Code", item.Wip_Code);
                        RequireZeroOrOne(errors, $"{prefix}.Passed", item.Passed);
                        RequireText(errors, $"{prefix}.File_Path", item.File_Path);
                        RequireText(errors, $"{prefix}.File_Name", item.File_Name);
                        RequireText(errors, $"{prefix}.Collect_Time", item.Collect_Time);
                    }
                }
                break;

            case ResultDataUploadElectrodeRequest value:
                ValidateResultHeader(errors, value.Start_Time, value.End_Time);
                if (RequireList(errors, "Out_List", value.Out_List))
                {
                    for (var index = 0; index < value.Out_List.Count; index++)
                    {
                        var item = value.Out_List[index];
                        var prefix = $"Out_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Out_Lot_No", item.Out_Lot_No);
                        RequireText(errors, $"{prefix}.Finish_Qty", item.Finish_Qty);
                        RequireAnyText(errors, $"{prefix}.In_Lot_No/In_Tray_No", item.In_Lot_No, item.In_Tray_No);
                        if (item.Param_List is not null)
                        {
                            for (var paramIndex = 0; paramIndex < item.Param_List.Count; paramIndex++)
                            {
                                var param = item.Param_List[paramIndex];
                                var paramPrefix = $"{prefix}.Param_List[{paramIndex}]";
                                if (param is null)
                                {
                                    errors.Add($"{paramPrefix} 不能为空。");
                                    continue;
                                }

                                RequireText(errors, $"{paramPrefix}.Param_Code", param.Param_Code);
                                RequireText(errors, $"{paramPrefix}.Param_Value", param.Param_Value);
                            }
                        }
                    }
                }
                break;

            case ResultDataUploadAssemblyRequest value:
                ValidateResultHeader(errors, value.Start_Time, value.End_Time);
                if (RequireList(errors, "Out_List", value.Out_List))
                {
                    for (var index = 0; index < value.Out_List.Count; index++)
                    {
                        var item = value.Out_List[index];
                        var prefix = $"Out_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Out_Lot_No", item.Out_Lot_No);
                        RequireZeroOrOne(errors, $"{prefix}.Is_NG", item.Is_NG);
                        RequireAnyText(errors, $"{prefix}.In_Lot_No/In_Tray_No", item.In_Lot_No, item.In_Tray_No);
                        ValidateParams(errors, $"{prefix}.Param_List", item.Param_List);
                    }
                }
                break;

            case StepResultDataUploadAssemblyRequest value:
                ValidateResultHeader(errors, value.Start_Time, value.End_Time);
                if (RequireList(errors, "Out_List", value.Out_List))
                {
                    for (var index = 0; index < value.Out_List.Count; index++)
                    {
                        var item = value.Out_List[index];
                        var prefix = $"Out_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Out_Lot_No", item.Out_Lot_No);
                        RequireZeroOrOne(errors, $"{prefix}.Is_NG", item.Is_NG);
                        ValidateStepResultParams(errors, $"{prefix}.Param_List", item.Param_List);
                        if (item.Step_List is not null)
                        {
                            for (var stepIndex = 0; stepIndex < item.Step_List.Count; stepIndex++)
                            {
                                var step = item.Step_List[stepIndex];
                                var stepPrefix = $"{prefix}.Step_List[{stepIndex}]";
                                if (step is null)
                                {
                                    errors.Add($"{stepPrefix} 不能为空。");
                                    continue;
                                }

                                RequireText(errors, $"{stepPrefix}.Step_No", step.Step_No);
                                if (step.Step_Param_List is not null)
                                {
                                    for (var stepParamIndex = 0; stepParamIndex < step.Step_Param_List.Count; stepParamIndex++)
                                    {
                                        var stepParam = step.Step_Param_List[stepParamIndex];
                                        var stepParamPrefix = $"{stepPrefix}.Step_Param_List[{stepParamIndex}]";
                                        if (stepParam is null)
                                        {
                                            errors.Add($"{stepParamPrefix} 不能为空。");
                                            continue;
                                        }

                                        RequireText(errors, $"{stepParamPrefix}.Step_Param_Code", stepParam.Step_Param_Code);
                                        RequireText(errors, $"{stepParamPrefix}.Step_Param_Value", stepParam.Step_Param_Value);
                                    }
                                }
                            }
                        }
                    }
                }
                break;

            case SortResultDataUploadAssemblyRequest value:
                ValidateResultHeader(errors, value.Start_Time, value.End_Time);
                if (RequireList(errors, "Out_List", value.Out_List))
                {
                    for (var index = 0; index < value.Out_List.Count; index++)
                    {
                        var item = value.Out_List[index];
                        var prefix = $"Out_List[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Out_Lot_No", item.Out_Lot_No);
                        RequireZeroOrOne(errors, $"{prefix}.Is_NG", item.Is_NG);
                        if (item.Param_List is not null)
                        {
                            for (var paramIndex = 0; paramIndex < item.Param_List.Count; paramIndex++)
                            {
                                var param = item.Param_List[paramIndex];
                                var paramPrefix = $"{prefix}.Param_List[{paramIndex}]";
                                if (param is null)
                                {
                                    errors.Add($"{paramPrefix} 不能为空。");
                                    continue;
                                }

                                RequireText(errors, $"{paramPrefix}.Param_Code", param.Param_Code);
                                RequireText(errors, $"{paramPrefix}.Param_Value", param.Param_Value);
                            }
                        }
                    }
                }
                break;

            case TraycodeCheckRequest value:
                RequireText(errors, "Tray_Code", value.Tray_Code);
                break;

            case BindingCellCheckRequest value:
                RequireText(errors, "Cell_Code", value.Cell_Code);
                break;

            case CellBindingRequest value:
                RequireText(errors, "Tray_Code", value.Tray_Code);
                if (value.Binding_Type is not (1 or 2))
                    errors.Add("Binding_Type 必须为 1 或 2。");
                if (RequireList(errors, "Binding_Detail", value.Binding_Detail))
                {
                    var cellCodes = new HashSet<string>(StringComparer.Ordinal);
                    for (var index = 0; index < value.Binding_Detail.Count; index++)
                    {
                        var item = value.Binding_Detail[index];
                        var prefix = $"Binding_Detail[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Cell_Code", item.Cell_Code);
                        RequireLocation(errors, $"{prefix}.Location", item.Location);
                        if (!string.IsNullOrWhiteSpace(item.Cell_Code) && !cellCodes.Add(item.Cell_Code))
                            errors.Add($"Binding_Detail 中存在重复的 Cell_Code：{item.Cell_Code}。");
                    }
                }
                break;

            case TraycodeInStationRequest value:
                RequireText(errors, "Tray_Code", value.Tray_Code);
                if (!string.IsNullOrWhiteSpace(value.Tray_In_Type) && value.Tray_In_Type is not ("1" or "2"))
                    errors.Add("Tray_In_Type 必须为 1 或 2。");
                break;

            case TraycodeOutStationRequest value:
                ValidateResultHeader(errors, value.Start_Time, value.End_Time);
                RequireText(errors, "Tray_Code", value.Tray_Code);
                RequireZeroOrOne(errors, "Is_NG", value.Is_NG);
                ValidateParams(errors, "Param_List", value.Param_List);
                if (value.Step_List is not null)
                {
                    for (var stepIndex = 0; stepIndex < value.Step_List.Count; stepIndex++)
                    {
                        var step = value.Step_List[stepIndex];
                        var stepPrefix = $"Step_List[{stepIndex}]";
                        if (step is null)
                        {
                            errors.Add($"{stepPrefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{stepPrefix}.Step", step.Step);
                        if (step.Step_Param_List is not null)
                        {
                            for (var paramIndex = 0; paramIndex < step.Step_Param_List.Count; paramIndex++)
                            {
                                var param = step.Step_Param_List[paramIndex];
                                var paramPrefix = $"{stepPrefix}.Step_Param_List[{paramIndex}]";
                                if (param is null)
                                {
                                    errors.Add($"{paramPrefix} 不能为空。");
                                    continue;
                                }

                                RequireText(errors, $"{paramPrefix}.Step_Param_Code", param.Step_Param_Code);
                                RequireText(errors, $"{paramPrefix}.Step_Param_Value", param.Step_Param_Value);
                            }
                        }
                    }
                }
                break;

            case NGCellOutRequest value:
                RequireText(errors, "Tray_Code", value.Tray_Code);
                if (RequireList(errors, "Cell_Codes", value.Cell_Codes))
                {
                    for (var index = 0; index < value.Cell_Codes.Count; index++)
                    {
                        var item = value.Cell_Codes[index];
                        var prefix = $"Cell_Codes[{index}]";
                        if (item is null)
                        {
                            errors.Add($"{prefix} 不能为空。");
                            continue;
                        }

                        RequireText(errors, $"{prefix}.Cell_Code", item.Cell_Code);
                        RequireText(errors, $"{prefix}.NG_Code", item.NG_Code);
                        RequireLocation(errors, $"{prefix}.Location", item.Location);
                        RequireText(errors, $"{prefix}.NG_Source_Equip", item.NG_Source_Equip);
                    }
                }
                break;

            case CellUnbindingRequest value:
                RequireText(errors, "Tray_Code", value.Tray_Code);
                break;
        }

        return errors;
    }

    private static void ValidateResultHeader(List<string> errors, string startTime, string endTime)
    {
        RequireText(errors, "Start_Time", startTime);
        RequireText(errors, "End_Time", endTime);
    }

    private static void ValidateParams(
        List<string> errors,
        string name,
        List<ResultDataUploadAssemblyParam>? list)
    {
        if (list is null)
            return;
        for (var index = 0; index < list.Count; index++)
        {
            var item = list[index];
            var prefix = $"{name}[{index}]";
            if (item is null)
            {
                errors.Add($"{prefix} 不能为空。");
                continue;
            }

            RequireText(errors, $"{prefix}.Param_Code", item.Param_Code);
            RequireText(errors, $"{prefix}.Param_Value", item.Param_Value);
        }
    }

    private static void ValidateParams(
        List<string> errors,
        string name,
        List<TraycodeOutStationParam>? list)
    {
        if (list is null)
            return;
        for (var index = 0; index < list.Count; index++)
        {
            var item = list[index];
            var prefix = $"{name}[{index}]";
            if (item is null)
            {
                errors.Add($"{prefix} 不能为空。");
                continue;
            }

            RequireText(errors, $"{prefix}.Param_Code", item.Param_Code);
            RequireText(errors, $"{prefix}.Param_Value", item.Param_Value);
        }
    }

    private static void ValidateStepResultParams(
        List<string> errors,
        string name,
        List<StepResultDataUploadAssemblyParam>? list)
    {
        if (list is null)
            return;
        for (var index = 0; index < list.Count; index++)
        {
            var item = list[index];
            var prefix = $"{name}[{index}]";
            if (item is null)
            {
                errors.Add($"{prefix} 不能为空。");
                continue;
            }

            RequireText(errors, $"{prefix}.Param_Code", item.Param_Code);
            RequireText(errors, $"{prefix}.Param_Value", item.Param_Value);
        }
    }

    private static void RequireText(List<string> errors, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            errors.Add($"{name} 不能为空。");
    }

    private static void RequireNotNull<T>(List<string> errors, string name, T? value) where T : struct
    {
        if (value is null)
            errors.Add($"{name} 不能为空。");
    }

    private static void RequireZeroOrOne(List<string> errors, string name, int? value)
    {
        if (value is null)
            errors.Add($"{name} 不能为空。");
        else if (value is not (0 or 1))
            errors.Add($"{name} 必须为 0 或 1。");
    }

    private static void RequireLocation(List<string> errors, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{name} 不能为空。");
            return;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ||
            number is < 1 or > 99)
        {
            errors.Add($"{name} 必须为 1-99 的整数。");
        }
    }

    private static bool RequireList<T>(List<string> errors, string name, List<T>? list)
    {
        if (list is null || list.Count == 0)
        {
            errors.Add($"{name} 不能为空。");
            return false;
        }

        return true;
    }

    private static void RequireAnyText(List<string> errors, string name, List<string>? first, List<string>? second)
    {
        if ((first is null || !first.Any(value => !string.IsNullOrWhiteSpace(value))) &&
            (second is null || !second.Any(value => !string.IsNullOrWhiteSpace(value))))
        {
            errors.Add($"{name} 不能同时为空。");
        }
    }
}
