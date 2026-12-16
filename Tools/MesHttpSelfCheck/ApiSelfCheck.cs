using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Contracts;
using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Models.Api;
using Plugins.MES.Services;

internal static class ApiSelfCheck
{
    private const string BaseUrl = "http://127.0.0.1:9000/";
    private const string SuccessJson = """{"Return_Code":"S","Msg":"成功"}""";

    public static async Task RunAllAsync(List<string> failures)
    {
        await TestAllEndpointsAsync(failures);
        await TestBusinessResultsAsync(failures);
        await TestDebugValidationAsync(failures);
    }

    private static async Task TestAllEndpointsAsync(List<string> failures)
    {
        await RunEndpointAsync(failures, "Heartbeat",
            new HeartbeatRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS003",
                Upload_Time = "2023/12/09 09:00:00",
                Is_Online = true
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS003","Upload_Time":"2023/12/09 09:00:00","Is_Online":true}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.HeartbeatAsync(request, token));

        await RunEndpointAsync(failures, "StateAndStopReasonUpload",
            new StateAndStopReasonUploadRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS001",
                Upload_Time = "2022/11/10 11:30:21",
                Status = 2,
                Start_Time = "2022/11/10 11:30:21",
                Reason_Code = 2
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS001","Upload_Time":"2022/11/10 11:30:21","Status":2,"Start_Time":"2022/11/10 11:30:21","Reason_Code":2}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.StateAndStopReasonUploadAsync(request, token));

        await RunEndpointAsync(failures, "AlarmUpload",
            new AlarmUploadRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "ZHJ",
                Upload_Time = "2022/10/09 09:40:00",
                Alarm_List =
                [
                    new AlarmUploadItem { Alarm_Value = 1, Alarm_Code = "111", Start_Time = "2023/03/20 11:30:21" },
                    new AlarmUploadItem { Alarm_Value = 0, Alarm_Code = "111", Start_Time = "2023/03/20 11:31:21" }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"ZHJ","Upload_Time":"2022/10/09 09:40:00","Alarm_List":[{"Alarm_Value":1,"Alarm_Code":"111","Start_Time":"2023/03/20 11:30:21"},{"Alarm_Value":0,"Alarm_Code":"111","Start_Time":"2023/03/20 11:31:21"}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.AlarmUploadAsync(request, token));

        await RunEndpointAsync(failures, "ProcessDataUpload",
            new ProcessDataUploadRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/12/09 09:00:00",
                Param_List =
                [
                    new ProcessDataUploadParam { Param_Code = "Param1", Param_Value = "123" },
                    new ProcessDataUploadParam { Param_Code = "Param2", Param_Value = "456" }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/12/09 09:00:00","Param_List":[{"Param_Code":"Param1","Param_Value":"123"},{"Param_Code":"Param2","Param_Value":"456"}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.ProcessDataUploadAsync(request, token));

        await RunEndpointAsync(failures, "ToolingUsageUpload",
            new ToolingUsageUploadRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS001",
                Upload_Time = "2021/11/10 11:30:21",
                Start_Time = "2022/07/14 11:30:21",
                Tooling_List =
                [
                    new ToolingUsageItem { Tooling_Location = "GZ1001", Usage = 300m },
                    new ToolingUsageItem { Tooling_Location = "GZ1002", Usage = 12000m }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS001","Upload_Time":"2021/11/10 11:30:21","Start_Time":"2022/07/14 11:30:21","Tooling_List":[{"Tooling_Location":"GZ1001","Usage":300},{"Tooling_Location":"GZ1002","Usage":12000}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.ToolingUsageUploadAsync(request, token));

        await RunEndpointAsync(failures, "File_PathUpload",
            new File_PathUploadRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS003",
                Upload_Time = "2022/10/08 09:25:00",
                Product_List =
                [
                    new File_PathUploadProduct
                    {
                        Wip_Code = "WIPZHJC8Y003",
                        Passed = 0,
                        File_Path = "/Phone/",
                        File_Name = "222",
                        Collect_Time = "2022/10/08 09:25:00"
                    }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS003","Upload_Time":"2022/10/08 09:25:00","Product_List":[{"Wip_Code":"WIPZHJC8Y003","Passed":0,"File_Path":"/Phone/","File_Name":"222","Collect_Time":"2022/10/08 09:25:00"}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.File_PathUploadAsync(request, token));

        await RunEndpointAsync(failures, "LoginCheck",
            new LoginCheckRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS000",
                Check_Time = "2022/12/30 11:30:21",
                User_Name = "ws1",
                Password = "1"
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS000","Check_Time":"2022/12/30 11:30:21","User_Name":"ws1","Password":"1"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.LoginCheckAsync(request, token));

        await RunEndpointAsync(failures, "RawMaterialFeedingCheck",
            new RawMaterialFeedingCheckRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Feeding_Code = "WS001",
                Check_Time = "2022/10/09 09:00:00",
                Manufacture_Code = "",
                Lot_No = "CSHRK-20220909-0001|01010107.cs.0909.01|01010107|2022-09-05|GYSBM016",
                Qty = 0.01m,
                Operator = "wxl"
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Feeding_Code":"WS001","Check_Time":"2022/10/09 09:00:00","Manufacture_Code":"","Lot_No":"CSHRK-20220909-0001|01010107.cs.0909.01|01010107|2022-09-05|GYSBM016","Qty":0.01,"Operator":"wxl"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.RawMaterialFeedingCheckAsync(request, token));

        await RunEndpointAsync(failures, "WIPFeedingCheck",
            new WIPFeedingCheckRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Manufacture_Code = "",
                Feeding_Code = "WS-DP-01-02",
                Check_Time = "2023/01/29 13:50:00",
                Wip_No = "WIPZHKD0X001",
                Qty = 1m,
                Operator = "wxl"
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Manufacture_Code":"","Feeding_Code":"WS-DP-01-02","Check_Time":"2023/01/29 13:50:00","Wip_No":"WIPZHKD0X001","Qty":1,"Operator":"wxl"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.WIPFeedingCheckAsync(request, token));

        await RunEndpointAsync(failures, "WIPInStationCheck",
            new WIPInStationCheckRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "DP",
                Check_Time = "2023/04/13 11:36:21",
                Operator = "张三",
                Wip_List =
                [
                    new WIPInStationCheckWip { WIP_NO = "LDX-20230413-022" },
                    new WIPInStationCheckWip { WIP_NO = "LDX-20230413-052" }
                ]
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"DP","Check_Time":"2023/04/13 11:36:21","Wip_List":[{"WIP_NO":"LDX-20230413-022"},{"WIP_NO":"LDX-20230413-052"}],"Operator":"张三"}""",
            """{"Msg":"部分失败","Return_Code":"F","Data":[{"Msg":"根据在制品【LDX-20230413-052】获取当前工序失败","Return_Code":"E2302","WIP_NO":"LDX-20230413-052"}]}""",
            MesApiStatus.PartialSuccess,
            (api, request, token) => api.WIPInStationCheckAsync(request, token),
            result =>
            {
                Check(result.ReturnCode == "F" && result.Message == "部分失败", "WIPInStationCheck 部分失败信息解析错误。");
                Check(result.Response?.Data?.Count == 1 &&
                      result.Response.Data[0].EffectiveWipNo == "LDX-20230413-052" &&
                      result.Response.Data[0].Return_Code == "E2302" &&
                      result.Response.Data[0].Msg == "根据在制品【LDX-20230413-052】获取当前工序失败",
                    "WIPInStationCheck 部分失败 Data 解析错误。");
            },
            failures);

        await RunEndpointAsync(failures, "TrayCodeFeedingCheck",
            new TrayCodeFeedingCheckRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Feeding_Code = "WS-DP-01-02",
                Check_Time = "2022/10/09 10:00:00",
                Tray_Code = "aa001"
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Feeding_Code":"WS-DP-01-02","Check_Time":"2022/10/09 10:00:00","Tray_Code":"aa001"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.TrayCodeFeedingCheckAsync(request, token));

        await RunEndpointAsync(failures, "WIPRepeatabilitycheck",
            new WIPRepeatabilitycheckRequest
            {
                EquipPC_ID = "EP-JB-001",
                EquipPC_Password = "123123123",
                Equip_Code = "P1JBZ001",
                Check_Time = "2021/11/10 11:30:21",
                Wip_No = "C001"
            },
            """{"EquipPC_ID":"EP-JB-001","EquipPC_Password":"123123123","Equip_Code":"P1JBZ001","Check_Time":"2021/11/10 11:30:21","Wip_No":"C001"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.WIPRepeatabilitycheckAsync(request, token));

        await RunEndpointAsync(failures, "MaterialUniqueCheck",
            new MaterialUniqueCheckRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "MZDD",
                Check_Time = "2023/04/16 12:33:26",
                Manufacture_Code = "MO1681372916369_2",
                Lot_No = "ZHMZ20230417-002",
                Barcodes =
                [
                    new MaterialUniqueCheckBarcode
                    {
                        Material_Code = "019wl-mzdd",
                        Barcode = "CG20230414|20230414|019wl-mzdd|2023-04-02|GYS001"
                    }
                ]
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"MZDD","Check_Time":"2023/04/16 12:33:26","Manufacture_Code":"MO1681372916369_2","Lot_No":"ZHMZ20230417-002","Barcodes":[{"Material_Code":"019wl-mzdd","Barcode":"CG20230414|20230414|019wl-mzdd|2023-04-02|GYS001"}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.MaterialUniqueCheckAsync(request, token));

        await RunEndpointAsync(failures, "DataRequestOperation",
            new DataRequestOperationRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "HC-HW001",
                Request_Time = "2023/10/10 11:00:00",
                Wip_No = "DXM-HW202211090003",
                Param_List =
                [
                    new DataRequestOperationParam { OP_Code = "gxbm016", Param_Codes = ["001"] }
                ]
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"HC-HW001","Request_Time":"2023/10/10 11:00:00","Wip_No":"DXM-HW202211090003","Param_List":[{"OP_Code":"gxbm016","Param_Codes":["001"]}]}""",
            """{"Msg":"成功","Return_Code":"S","Data":[{"OP_CODE":"gx016","PARAM_LIST":[{"PARAM_VALUE":"2","PARAM_CODE":"001"}]}]}""",
            MesApiStatus.Success,
            (api, request, token) => api.DataRequestOperationAsync(request, token),
            result =>
            {
                Check(result.Response?.Data?.Count == 1 &&
                      result.Response.Data[0].OP_CODE == "gx016" &&
                      result.Response.Data[0].PARAM_LIST.Count == 1 &&
                      result.Response.Data[0].PARAM_LIST[0].PARAM_CODE == "001" &&
                      result.Response.Data[0].PARAM_LIST[0].PARAM_VALUE == "2",
                    "DataRequestOperation 嵌套响应解析错误。");
            },
            failures);

        await RunEndpointAsync(failures, "RequestWipNo",
            new RequestWipNoRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "ZHJ",
                Request_Time = "2023/04/04 10:10:00"
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"ZHJ","Request_Time":"2023/04/04 10:10:00"}""",
            """{"Return_Code":"S","Msg":"成功","WIPNO":["WIPZFQE0A001","WIPZFQE0A002"]}""",
            MesApiStatus.Success,
            (api, request, token) => api.RequestWipNoAsync(request, token),
            result => Check(result.Response?.WIPNO?.SequenceEqual(["WIPZFQE0A001", "WIPZFQE0A002"]) == true,
                "RequestWipNo WIPNO 解析错误。"),
            failures);

        await RunEndpointAsync(failures, "GenerateWipNo",
            new GenerateWipNoRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "ZTB",
                Request_Time = "2023/04/04 14:14:00",
                Manufacture_Code = "MO1665279808574_3",
                Feeding_WIP = "WIPZTBE0A002",
                Generate_Qty = 1m,
                Operator = "ws"
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"ZTB","Request_Time":"2023/04/04 14:14:00","Manufacture_Code":"MO1665279808574_3","Feeding_WIP":"WIPZTBE0A002","Generate_Qty":1,"Operator":"ws"}""",
            """{"Return_Code":"S","Msg":"成功","WIPNO":["WIP1030G9G009","WIP1030G9G010"]}""",
            MesApiStatus.Success,
            (api, request, token) => api.GenerateWipNoAsync(request, token),
            result => Check(result.Response?.WIPNO?.Count == 2 && result.ReturnCode == "S", "GenerateWipNo 响应解析错误。"),
            failures);

        await RunEndpointAsync(failures, "ResultDataUploadElectrode",
            new ResultDataUploadElectrodeRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/02/01 13:04:21",
                Start_Time = "2023/01/10 11:29:21",
                End_Time = "2023/01/10 11:30:21",
                Manufacture_Code = "MO1673092889969_3",
                Remark = "",
                Operator = "ws",
                Out_List =
                [
                    new ResultDataUploadElectrodeOutItem
                    {
                        Out_Lot_No = "WIPTB0033",
                        Finish_Qty = "1.3",
                        Out_Tray_No = "",
                        Batch_Code = [],
                        In_Lot_No = ["WIPZHLD0W001"],
                        In_Tray_No = [],
                        NG_Detail = [new ResultDataUploadElectrodeNgDetail { NG_Code = "", NG_Qty = "1" }],
                        Param_List = [new ResultDataUploadElectrodeParam { Param_Code = "param1", Param_Value = "1" }]
                    }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/02/01 13:04:21","Start_Time":"2023/01/10 11:29:21","End_Time":"2023/01/10 11:30:21","Manufacture_Code":"MO1673092889969_3","Remark":"","Operator":"ws","Out_List":[{"Out_Lot_No":"WIPTB0033","Finish_Qty":"1.3","Out_Tray_No":"","Batch_Code":[],"In_Lot_No":["WIPZHLD0W001"],"In_Tray_No":[],"NG_Detail":[{"NG_Code":"","NG_Qty":"1"}],"Param_List":[{"Param_Code":"param1","Param_Value":"1"}]}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.ResultDataUploadElectrodeAsync(request, token));

        await RunEndpointAsync(failures, "ResultDataUploadAssembly",
            new ResultDataUploadAssemblyRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/02/01 13:04:21",
                Start_Time = "2023/01/10 11:29:21",
                End_Time = "2023/01/10 11:30:21",
                Manufacture_Code = "MO1673092889969_3",
                Remark = "",
                Operator = "ws",
                Out_List =
                [
                    new ResultDataUploadAssemblyOutItem
                    {
                        Out_Lot_No = "WIPTB0033",
                        Is_NG = 1,
                        Out_Tray_No = "",
                        Batch_Code = [],
                        In_Lot_No = ["WIPZHLD0W001"],
                        In_Tray_No = [],
                        NG_Code = ["A001", "A002"],
                        Param_List = [new ResultDataUploadAssemblyParam { Param_Code = "param1", Param_Value = "1" }]
                    }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/02/01 13:04:21","Start_Time":"2023/01/10 11:29:21","End_Time":"2023/01/10 11:30:21","Manufacture_Code":"MO1673092889969_3","Remark":"","Operator":"ws","Out_List":[{"Out_Lot_No":"WIPTB0033","Out_Tray_No":"","Batch_Code":[],"In_Lot_No":["WIPZHLD0W001"],"In_Tray_No":[],"Is_NG":1,"NG_Code":["A001","A002"],"Param_List":[{"Param_Code":"param1","Param_Value":"1"}]}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.ResultDataUploadAssemblyAsync(request, token));

        await RunEndpointAsync(failures, "StepResultDataUploadAssembly",
            new StepResultDataUploadAssemblyRequest
            {
                EquipPC_ID = "EP-JB-001",
                EquipPC_Password = "123123123",
                Equip_Code = "P1JBZ001",
                Upload_Time = "2021/11/10 11:30:21",
                Start_Time = "2021/11/10 11:20:21",
                End_Time = "2021/11/10 11:30:21",
                Manufacture_Code = "MO0001",
                Remark = "",
                Operator = "216016",
                Out_List =
                [
                    new StepResultDataUploadAssemblyOutItem
                    {
                        Out_Lot_No = "WIPTB0001",
                        Out_Tray_No = "",
                        Remark = "",
                        Batch_Code = ["BATCH1001", "BATCH1001"],
                        Is_NG = 1,
                        NG_Code = ["E001", "E002"],
                        Param_List =
                        [
                            new StepResultDataUploadAssemblyParam { Param_Code = "param1", Param_Value = "1" },
                            new StepResultDataUploadAssemblyParam { Param_Code = "param2", Param_Value = "2" },
                            new StepResultDataUploadAssemblyParam { Param_Code = "param3", Param_Value = "3" },
                            new StepResultDataUploadAssemblyParam { Param_Code = "param4", Param_Value = "4" }
                        ],
                        Step_List =
                        [
                            new StepResultDataUploadAssemblyStep
                            {
                                Step_No = "1",
                                Step_Param_List =
                                [
                                    new StepResultDataUploadAssemblyStepParam { Step_Param_Code = "param2", Step_Param_Value = "2" },
                                    new StepResultDataUploadAssemblyStepParam { Step_Param_Code = "param3", Step_Param_Value = "3" }
                                ]
                            },
                            new StepResultDataUploadAssemblyStep
                            {
                                Step_No = "2",
                                Step_Param_List =
                                [
                                    new StepResultDataUploadAssemblyStepParam { Step_Param_Code = "param2", Step_Param_Value = "2" },
                                    new StepResultDataUploadAssemblyStepParam { Step_Param_Code = "param3", Step_Param_Value = "3" }
                                ]
                            }
                        ]
                    }
                ]
            },
            """{"EquipPC_ID":"EP-JB-001","EquipPC_Password":"123123123","Equip_Code":"P1JBZ001","Upload_Time":"2021/11/10 11:30:21","Start_Time":"2021/11/10 11:20:21","End_Time":"2021/11/10 11:30:21","Manufacture_Code":"MO0001","Remark":"","Operator":"216016","Out_List":[{"Out_Lot_No":"WIPTB0001","Out_Tray_No":"","Batch_Code":["BATCH1001","BATCH1001"],"Is_NG":1,"NG_Code":["E001","E002"],"Remark":"","Param_List":[{"Param_Code":"param1","Param_Value":"1"},{"Param_Code":"param2","Param_Value":"2"},{"Param_Code":"param3","Param_Value":"3"},{"Param_Code":"param4","Param_Value":"4"}],"Step_List":[{"Step_No":"1","Step_Param_List":[{"Step_Param_Code":"param2","Step_Param_Value":"2"},{"Step_Param_Code":"param3","Step_Param_Value":"3"}]},{"Step_No":"2","Step_Param_List":[{"Step_Param_Code":"param2","Step_Param_Value":"2"},{"Step_Param_Code":"param3","Step_Param_Value":"3"}]}]}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.StepResultDataUploadAssemblyAsync(request, token));

        await RunEndpointAsync(failures, "SortResultDataUploadAssembly",
            new SortResultDataUploadAssemblyRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/02/01 13:04:21",
                Start_Time = "2023/01/10 11:29:21",
                End_Time = "2023/01/10 11:30:21",
                Manufacture_Code = "MO1673092889969_3",
                Remark = "",
                Operator = "ws",
                Out_List =
                [
                    new SortResultDataUploadAssemblyOutItem
                    {
                        Out_Lot_No = "WIPTB0033",
                        Is_NG = 1,
                        Out_Tray_No = "",
                        Gear = "",
                        Remark = "",
                        NG_Code = ["A001", "A002"],
                        Param_List = [new SortResultDataUploadAssemblyParam { Param_Code = "param1", Param_Value = "1" }]
                    }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/02/01 13:04:21","Start_Time":"2023/01/10 11:29:21","End_Time":"2023/01/10 11:30:21","Manufacture_Code":"MO1673092889969_3","Remark":"","Operator":"ws","Out_List":[{"Out_Lot_No":"WIPTB0033","Out_Tray_No":"","Gear":"","Is_NG":1,"NG_Code":["A001","A002"],"Remark":"","Param_List":[{"Param_Code":"param1","Param_Value":"1"}]}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.SortResultDataUploadAssemblyAsync(request, token));

        await RunEndpointAsync(failures, "TraycodeCheck",
            new TraycodeCheckRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/01/30 11:30:21",
                Tray_Code = "22"
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/01/30 11:30:21","Tray_Code":"22"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.TraycodeCheckAsync(request, token));

        await RunEndpointAsync(failures, "BindingCellCheck",
            new BindingCellCheckRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/01/30 11:30:21",
                Cell_Code = "WIPlh0003"
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/01/30 11:30:21","Cell_Code":"WIPlh0003"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.BindingCellCheckAsync(request, token));

        await RunEndpointAsync(failures, "CellBinding",
            new CellBindingRequest
            {
                EquipPC_ID = "EP-JB-001",
                EquipPC_Password = "123123123",
                Equip_Code = "P1JBZ001",
                Upload_Time = "2021/11/10 11:30:21",
                Tray_Code = "TP001",
                Operation = "1次组盘",
                Binding_Type = 1,
                Rewok_Process = "OCV电压异常返工流程",
                Binding_Detail = [new CellBindingDetail { Cell_Code = "XXXXX", Location = "1" }]
            },
            """{"EquipPC_ID":"EP-JB-001","EquipPC_Password":"123123123","Equip_Code":"P1JBZ001","Upload_Time":"2021/11/10 11:30:21","Tray_Code":"TP001","Operation":"1次组盘","Binding_Type":1,"Rewok_Process":"OCV电压异常返工流程","Binding_Detail":[{"Cell_Code":"XXXXX","Location":"1"}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.CellBindingAsync(request, token));

        await RunEndpointAsync(failures, "TraycodeInStation",
            new TraycodeInStationRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/01/30 11:30:21",
                Tray_Code = "aa016",
                Tray_In_Type = "1",
                Station = "1-1-1-1",
                Tray_In_Time = "2023/01/30 11:30:21",
                Operator = "ws"
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/01/30 11:30:21","Tray_Code":"aa016","Tray_In_Type":"1","Station":"1-1-1-1","Tray_In_Time":"2023/01/30 11:30:21","Operator":"ws"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.TraycodeInStationAsync(request, token));

        await RunEndpointAsync(failures, "TraycodeOutStation",
            new TraycodeOutStationRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS002",
                Upload_Time = "2023/02/01 13:04:21",
                Start_Time = "2023/01/10 11:29:21",
                End_Time = "2023/01/10 11:30:21",
                Manufacture_Code = "MO1673092889969_3",
                Remark = "",
                Operator = "ws",
                Tray_Code = "MO1673092889969_3",
                Is_NG = 0,
                NG_Code = ["A001"],
                Param_List =
                [
                    new TraycodeOutStationParam { Param_Code = "param1", Param_Value = "1" },
                    new TraycodeOutStationParam { Param_Code = "param2", Param_Value = "2" }
                ],
                Step_List =
                [
                    new TraycodeOutStationStep
                    {
                        Step = "1",
                        Step_Param_List =
                        [
                            new TraycodeOutStationStepParam { Step_Param_Code = "param2", Step_Param_Value = "2" },
                            new TraycodeOutStationStepParam { Step_Param_Code = "param3", Step_Param_Value = "3" }
                        ]
                    },
                    new TraycodeOutStationStep
                    {
                        Step = "2",
                        Step_Param_List =
                        [
                            new TraycodeOutStationStepParam { Step_Param_Code = "param2", Step_Param_Value = "2" },
                            new TraycodeOutStationStepParam { Step_Param_Code = "param3", Step_Param_Value = "3" }
                        ]
                    }
                ]
            },
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS002","Upload_Time":"2023/02/01 13:04:21","Start_Time":"2023/01/10 11:29:21","End_Time":"2023/01/10 11:30:21","Manufacture_Code":"MO1673092889969_3","Remark":"","Operator":"ws","Tray_Code":"MO1673092889969_3","Is_NG":0,"NG_Code":["A001"],"Param_List":[{"Param_Code":"param1","Param_Value":"1"},{"Param_Code":"param2","Param_Value":"2"}],"Step_List":[{"Step":"1","Step_Param_List":[{"Step_Param_Code":"param2","Step_Param_Value":"2"},{"Step_Param_Code":"param3","Step_Param_Value":"3"}]},{"Step":"2","Step_Param_List":[{"Step_Param_Code":"param2","Step_Param_Value":"2"},{"Step_Param_Code":"param3","Step_Param_Value":"3"}]}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.TraycodeOutStationAsync(request, token));

        await RunEndpointAsync(failures, "NGCellOut",
            new NGCellOutRequest
            {
                EquipPC_ID = "EP-JB-001",
                EquipPC_Password = "123123123",
                Equip_Code = "P1JBZ001",
                Upload_Time = "2021/11/10 11:30:21",
                Tray_Code = "TP001",
                Cell_Codes =
                [
                    new NGCellOutCell
                    {
                        Cell_Code = "XXXXXX",
                        NG_Code = "NG001",
                        Location = "89",
                        NG_Source_Equip = "SB001"
                    }
                ]
            },
            """{"EquipPC_ID":"EP-JB-001","EquipPC_Password":"123123123","Equip_Code":"P1JBZ001","Upload_Time":"2021/11/10 11:30:21","Tray_Code":"TP001","Cell_Codes":[{"Cell_Code":"XXXXXX","NG_Code":"NG001","Location":"89","NG_Source_Equip":"SB001"}]}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.NGCellOutAsync(request, token));

        await RunEndpointAsync(failures, "CellUnbinding",
            new CellUnbindingRequest
            {
                EquipPC_ID = "EP-JB-001",
                EquipPC_Password = "123123123",
                Equip_Code = "P1JBZ001",
                Upload_Time = "2021/11/10 11:30:21",
                Tray_Code = "TP001"
            },
            """{"EquipPC_ID":"EP-JB-001","EquipPC_Password":"123123123","Equip_Code":"P1JBZ001","Upload_Time":"2021/11/10 11:30:21","Tray_Code":"TP001"}""",
            SuccessJson, MesApiStatus.Success,
            (api, request, token) => api.CellUnbindingAsync(request, token));

        await RunEndpointAsync(failures, "WorkOrdersInfoRequest",
            new WorkOrdersInfoRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "ZTB",
                Request_Time = "2023/04/04 14:14:00"
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"ZTB","Request_Time":"2023/04/04 14:14:00"}""",
            """{"Msg":"成功","Return_Code":"S","Data":[{"LineCode":"101","Plan_Codes":[{"Plan_Code":"","Manufacture_Codes":[{"Manufacture_Code":"001000036738","Status":"2","ProductCode":"2101450XBW17B","OrderQuantity":"100","FINISH_QTY":"10","PlanStart":"2023-12-22 0:00:00","PlanEnd":"2023-12-26 0:00:00"},{"Manufacture_Code":"001000036737","Status":"2","ProductCode":"2101450XBW17A","OrderQuantity":"300","FINISH_QTY":"30","PlanStart":"2023-12-22 0:00:00","PlanEnd":"2023-12-26 0:00:00"}],"MixLines":[{"ProductCode":"2101450XBW17B","CycleQty":"1","PriorityLevel":"电池模组"},{"ProductCode":"2101450XBW17A","CycleQty":"3","PriorityLevel":"电池模组"}]}]}]}""",
            MesApiStatus.Success,
            (api, request, token) => api.WorkOrdersInfoRequestAsync(request, token),
            result =>
            {
                var line = result.Response?.Data?[0];
                var manufacture = line?.Plan_Codes?[0].Manufacture_Codes?[0];
                var mix = line?.Plan_Codes?[0].MixLines?[0];
                Check(line?.LineCode == "101", "WorkOrdersInfoRequest LineCode 解析错误。");
                Check(manufacture?.OrderQuantity == 100m && manufacture.FINISH_QTY == 10m,
                    "WorkOrdersInfoRequest 数量字段解析错误。");
                Check(manufacture?.PlanStart == "2023-12-22 0:00:00" && manufacture.PlanEnd == "2023-12-26 0:00:00",
                    "WorkOrdersInfoRequest 日期字段解析错误。");
                Check(mix?.CycleQty == 1m && mix.PriorityLevel == "电池模组",
                    "WorkOrdersInfoRequest MixLines 解析错误。");
            },
            failures);
    }

    private static async Task TestBusinessResultsAsync(List<string> failures)
    {
        var request = new LoginCheckRequest
        {
            EquipPC_ID = "WS001",
            EquipPC_Password = "1",
            Equip_Code = "WS000",
            Check_Time = "2022/12/30 11:30:21",
            User_Name = "ws1",
            Password = "1"
        };
        await RunEndpointAsync(failures, "LoginCheck",
            request,
            """{"EquipPC_ID":"WS001","EquipPC_Password":"1","Equip_Code":"WS000","Check_Time":"2022/12/30 11:30:21","User_Name":"ws1","Password":"1"}""",
            """{"Return_Code":"E2106","Msg":"密码不正确"}""",
            MesApiStatus.BusinessFailure,
            (api, req, token) => api.LoginCheckAsync(req, token),
            result =>
            {
                Check(result.ReturnCode == "E2106" && result.Message == "密码不正确",
                    "MES 业务失败信息未正确返回。");
                Check(!result.IsTransportFailure && result.StatusCode == 200,
                    "MES 业务失败被错误归类为 HTTP 通讯失败。");
            },
            failures);

        // MaterialUniqueCheck 部分失败响应含 Data 数组
        await RunEndpointAsync(failures, "MaterialUniqueCheck",
            new MaterialUniqueCheckRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "MZDD",
                Check_Time = "2023/04/16 12:33:26",
                Manufacture_Code = "",
                Lot_No = "ZHMZ20230417-002",
                Barcodes =
                [
                    new MaterialUniqueCheckBarcode
                    {
                        Material_Code = "019wl-mzdd",
                        Barcode = "CG20230414|20230414|019wl-mzdd|2023-04-02|GYS001"
                    }
                ]
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"MZDD","Check_Time":"2023/04/16 12:33:26","Manufacture_Code":"","Lot_No":"ZHMZ20230417-002","Barcodes":[{"Material_Code":"019wl-mzdd","Barcode":"CG20230414|20230414|019wl-mzdd|2023-04-02|GYS001"}]}""",
            """{"Return_Code":"F","Msg":"部分失败","Data":[{"Barcode":"CG20230414|20230414|019wl-mzdd|2023-04-02|GYS001","Return_Code":"E2807"}]}""",
            MesApiStatus.PartialSuccess,
            (api, req, token) => api.MaterialUniqueCheckAsync(req, token),
            result =>
            {
                Check(result.Response?.Data?.Count == 1 &&
                      result.Response.Data[0].Return_Code == "E2807" &&
                      result.Response.Data[0].Barcode == "CG20230414|20230414|019wl-mzdd|2023-04-02|GYS001",
                    "MaterialUniqueCheck 部分失败 Data 解析错误。");
            },
            failures);

        // GenerateWipNo 字段表定义的 Code 字段
        await RunEndpointAsync(failures, "GenerateWipNo",
            new GenerateWipNoRequest
            {
                EquipPC_ID = "zhouhua",
                EquipPC_Password = "123456",
                Equip_Code = "ZTB",
                Request_Time = "2023/04/04 14:14:00",
                Manufacture_Code = "",
                Feeding_WIP = "",
                Generate_Qty = 1m,
                Operator = ""
            },
            """{"EquipPC_ID":"zhouhua","EquipPC_Password":"123456","Equip_Code":"ZTB","Request_Time":"2023/04/04 14:14:00","Manufacture_Code":"","Feeding_WIP":"","Generate_Qty":1,"Operator":""}""",
            """{"Code":"S","Msg":"成功","WIPNO":["WIP1"]}""",
            MesApiStatus.Success,
            (api, req, token) => api.GenerateWipNoAsync(req, token),
            result => Check(result.ReturnCode == "S" && result.Response?.Code == "S" && result.Response?.WIPNO?.Count == 1,
                "GenerateWipNo Code 字段响应解析错误。"),
            failures);

        // HTTP 非成功状态码归类为通讯失败
        var transportHandler = new ApiHandler((_, _) => Task.FromResult(JsonResponse(500, "{\"Return_Code\":\"E\",\"Msg\":\"error\"}")));
        await using (var http = new MesService(new NoopLogger(), transportHandler))
        {
            await http.StartAsync(CancellationToken.None);
            var config = NewConfig(debugMode: false);
            var api = new MesApiService(http, () => config);
            var result = await api.HeartbeatAsync(new HeartbeatRequest
            {
                EquipPC_ID = "WS001",
                EquipPC_Password = "1",
                Equip_Code = "WS003",
                Upload_Time = "2023/12/09 09:00:00",
                Is_Online = true
            });
            Check(result.Status == MesApiStatus.TransportFailure && result.StatusCode == 500,
                "HTTP 500 未归类为通讯失败。");
            await http.StopAsync();
        }
    }

    private static async Task TestDebugValidationAsync(List<string> failures)
    {
        var handler = new ApiHandler((_, _) => Task.FromResult(JsonResponse(200, SuccessJson)));
        var config = NewConfig(debugMode: true);
        await using var http = new MesService(new NoopLogger(), handler);
        await http.StartAsync(CancellationToken.None);
        var api = new MesApiService(http, () => config);

        var invalidHeartbeat = await api.HeartbeatAsync(new HeartbeatRequest());
        Check(invalidHeartbeat.Status == MesApiStatus.DebugValidationFailed,
            "调试模式下空上传请求未触发表单字段校验失败。");
        Check(invalidHeartbeat.ValidationErrors.Count > 0, "调试校验未返回具体错误字段。");
        Check(handler.RequestCount == 0, "调试校验失败后仍然发送了 HTTP 请求。");

        var invalidAlarm = await api.AlarmUploadAsync(new AlarmUploadRequest
        {
            EquipPC_ID = "WS001",
            EquipPC_Password = "1",
            Equip_Code = "ZHJ",
            Upload_Time = "2022/10/09 09:40:00",
            Alarm_List =
            [
                new AlarmUploadItem
                {
                    Alarm_Value = 2,
                    Alarm_Code = "111",
                    Start_Time = "2023/03/20 11:30:21"
                }
            ]
        });
        Check(invalidAlarm.Status == MesApiStatus.DebugValidationFailed &&
              invalidAlarm.ValidationErrors.Any(error => error.Contains("Alarm_Value")),
            "Alarm_Value 非法值未被调试校验拦截。");
        Check(handler.RequestCount == 0, "Alarm_Value 调试校验失败后仍然发送了 HTTP 请求。");

        // 非上传类接口不执行上传字段调试校验
        var login = await api.LoginCheckAsync(new LoginCheckRequest());
        Check(login.Status == MesApiStatus.Success && handler.RequestCount == 1,
            "非上传类接口在调试模式下不应执行上传字段校验。");

        // 生产模式不执行调试字段校验
        config.DebugMode = false;
        var production = await api.HeartbeatAsync(new HeartbeatRequest());
        Check(production.Status == MesApiStatus.Success && handler.RequestCount == 2,
            "生产模式下错误地执行了调试字段校验。");

        // 调试模式合法上传请求正常发送
        config.DebugMode = true;
        var valid = await api.HeartbeatAsync(new HeartbeatRequest
        {
            EquipPC_ID = "WS003",
            EquipPC_Password = "1",
            Equip_Code = "WS003",
            Upload_Time = "2023/12/09 09:00:00",
            Is_Online = true
        });
        Check(valid.Status == MesApiStatus.Success && handler.RequestCount == 3,
            "调试模式下合法上传请求未能正常发送。");
        await http.StopAsync();
    }

    private static async Task RunEndpointAsync<TRequest, TResponse>(
        List<string> failures,
        string programName,
        TRequest request,
        string expectedRequestJson,
        string responseJson,
        MesApiStatus expectedStatus,
        Func<MesApiService, TRequest, CancellationToken, Task<MesApiResult<TResponse>>> invoke,
        Action<MesApiResult<TResponse>>? inspect = null,
        List<string>? failureList = null)
    {
        var target = failureList ?? failures;
        HttpRequestMessage? captured = null;
        string? capturedBody = null;
        var handler = new ApiHandler(async (httpRequest, cancellationToken) =>
        {
            captured = httpRequest;
            capturedBody = await httpRequest.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse(200, responseJson);
        });
        var config = NewConfig(debugMode: false);
        await using var http = new MesService(new NoopLogger(), handler);
        await http.StartAsync(CancellationToken.None);
        var api = new MesApiService(http, () => config);

        MesApiResult<TResponse> result;
        try
        {
            result = await invoke(api, request, CancellationToken.None);
        }
        finally
        {
            await http.StopAsync();
        }

        Check(target, captured?.RequestUri?.ToString() == BaseUrl + "api/" + programName,
            $"{programName} URL 错误：{captured?.RequestUri}");
        Check(target, captured?.Method == HttpMethod.Post, $"{programName} 请求方式不是 POST。");
        Check(target, capturedBody is not null && !capturedBody.Contains('\n') && !capturedBody.Contains('\r') &&
              !capturedBody.Contains(": ") && !capturedBody.Contains(", "),
            $"{programName} 请求 JSON 不是紧凑格式。");
        var expectedCanonical = NormalizeJson(expectedRequestJson);
        var actualCanonical = NormalizeJson(capturedBody ?? "");
        Check(target, actualCanonical == expectedCanonical,
            $"{programName} 请求 JSON 字段/类型不符。期望：{expectedCanonical}；实际：{actualCanonical}");
        Check(target, result.Status == expectedStatus,
            $"{programName} 调用状态不符：{result.Status}；错误：{result.ErrorMessage ?? result.Message}");
        inspect?.Invoke(result);
    }

    private static MesConfiguration NewConfig(bool debugMode) => new()
    {
        BaseUrl = BaseUrl,
        EquipPcId = "PC-01",
        EquipPcPassword = "Secret!Pass123",
        EquipCode = "EQ-01",
        TimeoutMs = 1000,
        DebugMode = debugMode
    };

    private static HttpResponseMessage JsonResponse(int statusCode, string body) => new((HttpStatusCode)statusCode)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static string NormalizeJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var builder = new StringBuilder();
        WriteElement(document.RootElement, builder);
        return builder.ToString();
    }

    private static void WriteElement(JsonElement element, StringBuilder builder)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                builder.Append('{');
                var firstProperty = true;
                foreach (var property in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (!firstProperty)
                        builder.Append(',');
                    firstProperty = false;
                    builder.Append(JsonSerializer.Serialize(property.Name)).Append(':');
                    WriteElement(property.Value, builder);
                }
                builder.Append('}');
                break;
            case JsonValueKind.Array:
                builder.Append('[');
                var firstItem = true;
                foreach (var item in element.EnumerateArray())
                {
                    if (!firstItem)
                        builder.Append(',');
                    firstItem = false;
                    WriteElement(item, builder);
                }
                builder.Append(']');
                break;
            case JsonValueKind.String:
                builder.Append(JsonSerializer.Serialize(element.GetString()));
                break;
            case JsonValueKind.Number:
                builder.Append(element.GetRawText());
                break;
            case JsonValueKind.True:
                builder.Append("true");
                break;
            case JsonValueKind.False:
                builder.Append("false");
                break;
            case JsonValueKind.Null:
                builder.Append("null");
                break;
        }
    }

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
            failures.Add(message);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            Program.Failures.Add(message);
    }

    private sealed class ApiHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        private int _requestCount;

        public ApiHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
            _send = send;

        public int RequestCount => Volatile.Read(ref _requestCount);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requestCount);
            return _send(request, cancellationToken);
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
