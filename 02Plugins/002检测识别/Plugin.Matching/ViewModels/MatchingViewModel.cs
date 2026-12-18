using EventMgrLib;
using HalconDotNet;
using Plugin.Matching.Model;
using Plugin.Matching.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.Services;
using VM.Start.ViewModels;
using VM.Start.Views.Dock;

namespace Plugin.Matching.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        InputImageLink,
        MathNum,
        InputRegion,
    }

    public enum eOperateCommand
    {
        StartLearn,
        Edit,
        EndLearn,
        EditOutArea,
        Cancel,
        AddTemplate,
        CopyTemplate,
        DeleteTemplate,
        ToggleTemplateEnabled
    }

    public enum eEditMode
    {
        正常显示,
        绘制涂抹,
        擦除涂抹,
    }

    public enum eDrawShape
    {
        圆形,
        矩形,
    }

    #endregion

    [Category("检测识别")]
    [DisplayName("模板匹配")]
    [ModuleImageName("Matching")]
    [Serializable]
    public class MatchingViewModel : ModuleBase
    {
        public override void SetDefaultLink()
        {
            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
            var moduls = VarLinkViewModel.Ins.Modules.LastOrDefault();
            if (moduls == null || moduls.VarModels.Count == 0)
            {
                return;
            }

            InputImageLinkText = $"&{moduls.DisplayName}.{moduls.VarModels[0].Name}";
        }

        [NonSerialized] List<Coord_Info> _matchCoords = new List<Coord_Info>();

        /// <summary>
        /// 与 _matchCoords 一一对应：每个匹配点来自哪个模板（1 起）。
        /// AddOutputParams 输出「模板索引」、结果表显示「模板」列都读它。
        /// </summary>
        [NonSerialized] List<int> _matchTplIds = new List<int>();

        public override bool ExeModule()
        {
            Stopwatch.Restart();
            try
            {
                ClearRoiAndText();
                CommonMethods.UIAsync(() => { MathTemplateModels.Clear(); });

                if (InputImageLinkText == null)
                {
                    Logger.AddLog(
                        $"流程[{Solution.Ins.GetProjectById(ModuleParam.ProjectID).ProjectInfo.ProcessName}]执行[{ModuleParam.ModuleName}]模块失败，未链接图像源！",
                        eMsgType.Warn
                    );
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                // 模板1 句柄是老配方的必需项；多模板下允许"只学了模板2+"，故放宽为
                // "至少有一个已学句柄"，循环里再逐个跳过未学习的模板。
                bool anyLearned = ModelImage != null && ModelImage.IsInitialized();
                if (!anyLearned && TplModels != null)
                    foreach (var h in TplModels)
                        if (h != null && h.IsInitialized()) { anyLearned = true; break; }
                if (!anyLearned)
                {
                    Logger.AddLog(
                        $"流程[{Solution.Ins.GetProjectById(ModuleParam.ProjectID).ProjectInfo.ProcessName}]执行[{ModuleParam.ModuleName}]模块失败，模版句柄为空！",
                        eMsgType.Warn
                    );
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                GetDispImage(InputImageLinkText);
                if (DispImage == null || !DispImage.IsInitialized())
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                HRegion searchRegion;

                switch (SearchRegionSource)
                {
                    case eSearchRegion.矩形1:
                    case eSearchRegion.矩形2:

                        searchRegion = RoiList[SearchRoiKey].GetRegion();
                        break;
                    case eSearchRegion.链接区域:
                        searchRegion = (HRegion)GetLinkValue(SearchRegionLink);
                        break;
                    default:
                        searchRegion = new HRegion(DispImage);
                        break;
                }


                _matchCoords = new List<Coord_Info>();
                _matchTplIds = new List<int>();
                // 每次执行都重新算输出位，避免上一次的空位/命中状态留到这次
                _rangeSlotMap = null;
                _rangeSlotHit = null;

                int mathNum = int.Parse(GetLinkValue(MathNum).ToString());
                // 如果检测重叠（配了干涉区域），则把模版数量设置为0，由循环内按干涉结果逐点剔除
                int modelNum = IsCheckOverlap ? 0 : mathNum;

                // 搜索区域共用：所有模板只做一次 ReduceDomain（决策#3）
                HImage imageReduce = new HImage(DispImage.ReduceDomain(searchRegion));

                // 取本次执行的模板集合：模板1以旧字段为准（老配方逐元素一致），模板2+ 用各自 JSON 参数。
                var execTpls = GetExecutionTemplates();

                // 多模板循环：每个启用模板各搜一遍，结果打上模板标签合并成一份候选集。
                var allHits = new List<MatchHit>();
                for (int tplId = 1; tplId <= execTpls.Length; tplId++)
                {
                    var tpl = execTpls[tplId - 1];
                    if (tpl == null || !tpl.Enabled) continue;

                    HHandle model = GetTemplateHandle(tplId);
                    if (model == null || !model.IsInitialized()) continue; // 该模板未学习，跳过

                    // 界面允许把角度范围写成 180 / -180（跨 360°，与 -180 / 180 等价）；
                    // HALCON 要求 angle_extent >= 0，统一归一化后再送进去（老配方正常范围不受影响）。
                    double angleStart = tplId == 1 ? EditViewModel.StartPhi : tpl.StartPhi;
                    double angleEnd = tplId == 1 ? EditViewModel.EndPhi : tpl.EndPhi;
                    TplParamSet.NormalizeAngleRange(ref angleStart, ref angleEnd);

                    // 模板1完全沿用旧字段值，保证老配方输出逐元素一致；模板2+ 用各自保存的参数。
                    var findModelParams = new FindModelParams
                    {
                        NumLevels = tplId == 1 ? Levels : tpl.Levels,
                        StarPhi = angleStart,
                        OverPhi = angleEnd,
                        MinScale = tplId == 1 ? EditViewModel.MinScale : tpl.MinScale,
                        MaxScale = tplId == 1 ? EditViewModel.MaxScale : tpl.MaxScale,
                        GreedDegree = tplId == 1 ? GreedDeg : tpl.GreedDeg,
                        NumberMatch = modelNum,
                        MinScore = tplId == 1 ? MinScore : tpl.MinScore,
                        MaxOverlap = tplId == 1 ? MaxOverlap : tpl.MaxOverlap
                    };

                    if (Find.FindModels(ModelType, imageReduce, model, findModelParams,
                            out List<Coord_Info> foundList) > 0)
                    {
                        double radius = GetTemplateRadius(tplId, tpl);
                        // 模板1角度补偿继续用基类 ModeCoord.Phi（恒 0），保证老行为；
                        // 模板2+ 用建模板时存下的参考角度。
                        double modePhi = tplId == 1 ? ModeCoord.Phi : tpl.ModePhi;
                        string name = string.IsNullOrEmpty(tpl.Name) ? "模板" + tplId : tpl.Name;
                        foreach (var coord in foundList)
                            allHits.Add(new MatchHit(coord, tplId, name, radius, modePhi));
                    }
                }

                if (allHits.Count > 0)
                {
                    // 跨模板去重（默认开）：把不同模板匹配到的同一目标合成一个点。
                    if (EnableCrossTplDedup && CrossTplDedupCoeff > 0)
                        allHits = DedupAcrossTemplates(allHits, CrossTplDedupCoeff);

                    // 合并后统一排序（模块级共用的 SortModels），字段与 Coord_Info 一致，
                    // 单模板时排序结果与改造前逐元素相同。
                    var sortedHits = SortHelper.SortByPriorities(allHits, SortModels).ToList();
                    // 再按坐标范围指定前几个输出位：P1/P2/P3 框内优先级最高的点依次占第 1/2/3 位，
                    // 其余点保持上面的优先级顺序接在后面
                    List<int> slotOfItem = null;
                    if (EnableRangeGroup)
                    {
                        var rangeResult = SortHelper.SortByRangeHeads(sortedHits, OutputRanges);
                        sortedHits = rangeResult.Items;
                        slotOfItem = rangeResult.SlotOfItem;
                        _rangeSlotHit = rangeResult.SlotHit;
                        // 每个已配置的组固定占一个输出位；先全部记为"空"，点确实进了输出才写上实际下标。
                        // 这样某个框里没有结果时，它那一组输出 0，不会让后面的组往前顶。
                        _rangeSlotMap = Enumerable.Repeat(-1, rangeResult.SlotCount).ToList();
                    }
                    // 匹配的坐标

                    for (int mathIndex = 0; mathIndex < sortedHits.Count; mathIndex++)
                    {
                        var hit = sortedHits[mathIndex];
                        var mathCoord = hit.Coord;
                        MathCoord = mathCoord;
                        //仿射变换-检测结果
                        HOperatorSet.VectorAngleToRigid(
                            0,
                            0,
                            0,
                            mathCoord.Y,
                            mathCoord.X,
                            mathCoord.Phi,
                            out var tempMat2D
                        );
                        // 匹配可能带缩放（最小/最大比例不是 1）：不带 scale 画轮廓，
                        // 轮廓会和实物差一圈，而且参考点也会算错
                        double matchScale = hit.ScaleOrOne;
                        if (Math.Abs(matchScale - 1.0) > 1e-6)
                        {
                            // ScaleLocal：先缩放轮廓再摆到匹配位置，位置不会被缩放带走
                            HOperatorSet.HomMat2dScaleLocal(tempMat2D, matchScale, matchScale, out tempMat2D);
                        }
                        //检测结果-对XLD应用任意加法 2D 变换。轮廓取命中模板自己的句柄，
                        // 模板1就是 ModelImage，与改造前逐元素一致。
                        HHandle hitModel = GetTemplateHandle(hit.TplId);
                        HXLDCont contourXld = hitModel is HShapeModel shapeModel
                            ? shapeModel.GetShapeModelContours(1).AffineTransContourXld(new HHomMat2D(tempMat2D))
                            : null;

                        // cross 点位（取命中模板自己的参考点；模板1沿用 EditViewModel.Points）
                        List<double> xs = new List<double>() { mathCoord.X };
                        List<double> ys = new List<double>() { mathCoord.Y };
                        var crossDelta = GetTemplateCrossDelta(hit.TplId, execTpls[hit.TplId - 1]);
                        if (crossDelta.has)
                        {
                            //检测中心-为输入点生成一个十字形状的 XLD 轮廓
                            Aff.Affine2d(tempMat2D, crossDelta.dx, crossDelta.dy, out var matchX, out var matchY);
                            xs.Add(matchX);
                            ys.Add(matchY);
                        }


                        Gen.GenCross(out var cross,
                            ys.ToArray(),
                            xs.ToArray(), 10, mathCoord.Phi);
                        string color = "red";
                        // 检查是否重叠（按命中模板自己的干涉区域判，模板之间不共用）
                        if (CheckInterference(mathCoord, hit.TplId, execTpls[hit.TplId - 1]))
                        {
                            color = "green";
                            // 这个点是不是某个输出位的组头：是就记下它最终落在输出的第几个位置，
                            // 没记上的组头（被数量限制截断、或被干涉剔除）保持 -1，输出 0
                            int slotOfThis = slotOfItem != null && mathIndex < slotOfItem.Count
                                ? slotOfItem[mathIndex]
                                : -1;
                            if (slotOfThis >= 0 && _rangeSlotMap != null && slotOfThis < _rangeSlotMap.Count)
                            {
                                _rangeSlotMap[slotOfThis] = _matchCoords.Count;
                            }

                            _matchCoords.Add(mathCoord);
                            _matchTplIds.Add(hit.TplId);
                        }

                        if (ShowResultContour)
                        {
                            var hrTypes = new List<(HRoiType type, string color, HObject obj)>
                            {
                                (HRoiType.参考坐标, "red", new HObject(Gen.GetCoord(DispImage, MathCoord))),
                                (HRoiType.检测中心, "cyan", new HObject(cross))
                            };
                            // 灰度模板没有形状轮廓， contours 为空时跳过这一项，避免空句柄抛异常
                            if (contourXld != null)
                                hrTypes.Add((HRoiType.检测结果, color, contourXld));

                            foreach (var (type, dispColor, obj) in hrTypes)
                            {
                                ShowHRoi(new HRoi(
                                    ModuleParam.ModuleEncode,
                                    ModuleParam.ModuleName,
                                    ModuleParam.Remarks,
                                    type,
                                    dispColor,
                                    obj,
                                    true,
                                    false
                                ));
                            }
                        }

                        // 补偿必须在早停之前完成：否则最后一个点会漏掉角度补偿，
                        // 与「跑完全部点再取前 N 个」的结果不一致。早停只是提前结束循环。
                        // 模板1仍用基类 ModeCoord.Phi（老行为）；模板2+用命中模板建模板时的参考角度。
                        MathCoord.Phi -= hit.ModePhi;
                        MathCoord.Status = true;

                        // 凑够数量立即退出：与是否勾选「显示结果轮廓」无关
                        if ((mathNum != 0) && (_matchCoords.Count >= mathNum))
                        {
                            break;
                        }
                    }

                    //ROI显示
                    if (ShowSearchRegion && ModuleView == null)
                    {
                        ShowHRoi(
                            new HRoi(
                                ModuleParam.ModuleEncode,
                                ModuleParam.ModuleName,
                                ModuleParam.Remarks,
                                HRoiType.搜索范围,
                                "blue",
                                searchRegion
                            )
                        );
                    }

                    if (ModuleView is MatchingView view && !view.IsClosed)
                    {
                        // 行在流程线程算好，再整批交给 UI —— 否则界面遍历集合时
                        // 可能正好被下一帧执行改写，表格会出现半新半旧的数据
                        var resultRows = BuildResultRows();
                        CommonMethods.UIAsync(() =>
                        {
                            MathTemplateModels.Clear();
                            foreach (var row in resultRows)
                            {
                                MathTemplateModels.Add(row);
                            }
                        });
                    }

                    ShowHRoi();


                    //   if (ModuleView != null)


                    if (_matchCoords.Count < mathNum)
                    {
                        ChangeModuleRunStatus(eRunStatus.NG);
                        return false;
                    }
                    else
                    {
                        ChangeModuleRunStatus(eRunStatus.OK);
                        return true;
                    }
                }

                MathCoord.Status = false;
                DispImage.mHRoi.Clear();
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }


            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }

        /// <summary>
        /// 生成「数据结果」表格的行。勾选了坐标范围分组时按输出位顺序展开：
        /// 第 1 行 = P1 位（该范围没匹配到就整行 0）、第 2 行 = P2 位 …… 再接其余匹配点。
        /// 这样表格行号与输出数组下标完全一致，现场拿表格核对 PLC 数据时不用再心算偏移。
        /// </summary>
        private List<MathTemplateModel> BuildResultRows()
        {
            var rows = new List<MathTemplateModel>();
            if (_matchCoords == null) return rows;

            bool bySlot = EnableRangeGroup && _rangeSlotMap != null && _rangeSlotMap.Count > 0;
            if (!bySlot)
            {
                for (int i = 0; i < _matchCoords.Count; i++)
                {
                    var coord = _matchCoords[i];
                    rows.Add(new MathTemplateModel
                    {
                        ID = i + 1,
                        TplId = i < _matchTplIds.Count ? _matchTplIds[i] : 0,
                        X = coord.X,
                        Y = coord.Y,
                        Deg = coord.Phi * 180 / Math.PI,
                        Score = coord.Score
                    });
                }
                return rows;
            }

            // 位名按「已启用范围」的顺序取，与 _rangeSlotMap 的下标一一对应
            var slotNames = OutputRanges
                .Where(r => r != null && r.IsEnabled)
                .Select(r => r.Name)
                .ToList();

            var order = SortHelper.BuildOutputOrder(_rangeSlotMap, _matchCoords.Count);
            for (int i = 0; i < order.Count; i++)
            {
                var row = order[i];
                string slotName = row.Slot >= 0
                    ? (row.Slot < slotNames.Count ? slotNames[row.Slot] : "P" + (row.Slot + 1))
                    : string.Empty;

                if (row.IsEmpty)
                {
                    // 该范围本次没有结果：与输出数组一致，整行补 0
                    rows.Add(new MathTemplateModel
                    {
                        ID = i + 1,
                        TplId = 0,
                        SlotName = slotName,
                        IsEmptySlot = true,
                        X = 0,
                        Y = 0,
                        Deg = 0,
                        Score = 0
                    });
                    continue;
                }

                var coord = _matchCoords[row.ItemIndex];
                rows.Add(new MathTemplateModel
                {
                    ID = i + 1,
                    TplId = row.ItemIndex < _matchTplIds.Count ? _matchTplIds[row.ItemIndex] : 0,
                    SlotName = slotName,
                    X = coord.X,
                    Y = coord.Y,
                    Deg = coord.Phi * 180 / Math.PI,
                    Score = coord.Score
                });
            }

            return rows;
        }

        public override void AddOutputParams()
        {
            base.AddOutputParams();
            // 根据sortModels 进行对matchCoords 进行多级排序

            // foreach (var mathCoord in MathCoordList)
            if (_matchCoords == null)
            {
                AddOutputParam("数量", "int", 0);
                return;
            }

            // 输出顺序：勾选了范围分组时，前 N 位固定对应 P1..PN（该范围里没有结果就输出 0），
            // 其余点按优先级顺序接在后面。没勾选时就是 _matchCoords 原序，与老版本一致。
            var outputIndexes = new List<int>();
            if (_rangeSlotMap != null)
            {
                outputIndexes.AddRange(_rangeSlotMap);
            }

            for (int i = 0; i < _matchCoords.Count; i++)
            {
                if (_rangeSlotMap != null && _rangeSlotMap.Contains(i)) continue;
                outputIndexes.Add(i);
            }

            var xs = new List<double>(outputIndexes.Count);
            var ys = new List<double>(outputIndexes.Count);
            var mxs = new List<double>(outputIndexes.Count);
            var mys = new List<double>(outputIndexes.Count);
            var degs = new List<double>(outputIndexes.Count);
            var scores = new List<double>(outputIndexes.Count);
            var tplIndexes = new List<int>(outputIndexes.Count);

            foreach (int index in outputIndexes)
            {
                // -1 = 该输出位范围内没有匹配结果，整组输出 0
                if (index < 0 || index >= _matchCoords.Count)
                {
                    xs.Add(0);
                    ys.Add(0);
                    mxs.Add(0);
                    mys.Add(0);
                    degs.Add(0);
                    scores.Add(0);
                    tplIndexes.Add(0);
                    continue;
                }

                var coord = _matchCoords[index];
                var mark = TranMathPointToMark(coord);
                xs.Add(coord.X);
                ys.Add(coord.Y);
                mxs.Add(mark.x);
                mys.Add(mark.y);
                degs.Add(coord.Phi * 180 / Math.PI);
                scores.Add(coord.Score);
                tplIndexes.Add(index < _matchTplIds.Count ? _matchTplIds[index] : 0);
            }

            AddOutputParam("数量", "int", _matchCoords.Count);
            // 数组长度含空位占位，按这个数量遍历 X/Y 才不会漏掉尾部的点
            AddOutputParam("输出位数量", "int", outputIndexes.Count, "按坐标范围分组后的输出位数（含空位）");
            AddOutputParam("X", "double[]", xs);
            AddOutputParam("Y", "double[]", ys);
            AddOutputParam("MX", "double[]", mxs, "自定义的匹配位置");
            AddOutputParam("MY", "double[]", mys, "自定义的匹配位置");

            AddOutputParam("Deg", "double[]", degs);
            AddOutputParam("Score", "double[]", scores);


            AddOutputParam("模板X", "double", ModeCoord.X);
            AddOutputParam("模板Y", "double", ModeCoord.Y);
            AddOutputParam("模板Deg", "double", ModeCoord.Phi * 180 / Math.PI);

            // 步骤③新增：每个输出点由哪个模板匹配到（1 起；空位为 0）。
            // 与 X/Y/Deg 同长度同顺序，下游不用也能照常跑。仅追加，不改上面任何参数。
            AddOutputParam("模板索引", "int[]", tplIndexes);
        }


        #region Prop

        private EditViewModel _editViewModel;

        /// <summary>
        /// 编辑模版Model
        /// </summary>
        public EditViewModel EditViewModel
        {
            get => _editViewModel ?? (_editViewModel = new EditViewModel());
            set => Set(ref _editViewModel, value);
        }

        /// <summary>
        /// 编辑模板外框
        /// </summary>
        private EditOutSideViewModel _editOutSideViewModel;


        public EditOutSideViewModel EditOutSideViewModel
        {
            get { return _editOutSideViewModel ?? (_editOutSideViewModel = new EditOutSideViewModel()); }
            set => Set(ref _editOutSideViewModel, value);
        }


        [NonSerialized] private bool _isStudying = false;

        // 检测是否重叠

        // 检测是否重叠：任意一个模板设了干涉区域就要按"先找全、再逐点剔"的方式跑，
        // 否则每个模板只取前 N 个，干涉剔除后数量会不够。
        public bool IsCheckOverlap
        {
            get
            {
                // 清空后 FinalRegion 可能是一份"已初始化的空区域"（CountObj=0），
                // 只有真正有像素的干涉区域才算做过干涉判定
                if (HasRegionContent(EditOutSideViewModel.FinalRegion))
                    return true;
                try
                {
                    var arr = EnsureRuntime();
                    for (int i = 1; i < arr.Length; i++)
                        if (arr[i] != null && arr[i].HasOutRegion) return true;
                }
                catch (Exception ex)
                {
                    Logger.AddLog(ModuleParam.ModuleName + "：读取多模板干涉设置失败。" + ex.Message,
                        eMsgType.Warn);
                }
                return false;
            }
        }

        ObservableCollection<SortModel> sortModels = new ObservableCollection<SortModel>()
        {
            new SortModel() { Property = "X", SortMode = "DESC" },
            new SortModel() { Property = "Y", SortMode = "DESC" }
        };


        public ObservableCollection<SortModel> SortModels
        {
            get =>
                sortModels ?? (sortModels = new ObservableCollection<SortModel>()
                {
                    new SortModel() { Property = "X", SortMode = "DESC" },
                    new SortModel() { Property = "Y", SortMode = "DESC" }
                });
            set => Set(ref sortModels, value);
        }

        public List<string> SortProperties => typeof(Coord_Info).GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Select(x => x.Name)
            .ToList();

        public List<string> SortModes => new List<string>() { "ASC", "DESC" };

        private bool _enableRangeGroup;

        /// <summary>
        /// 按坐标范围指定前几个输出位：P1 框内优先级最高的点作为输出第 1 位，
        /// P2、P3 依次占第 2、3 位，其余点按原优先级顺序接在后面。
        /// </summary>
        public bool EnableRangeGroup
        {
            get => _enableRangeGroup;
            set
            {
                if (_enableRangeGroup == value) return;
                Set(ref _enableRangeGroup, value);
                ResetRangeResult();
                RequestRangeRedraw();
            }
        }

        private ObservableCollection<OutputRangeModel> _outputRanges;

        /// <summary>
        /// 输出前 3 组点位坐标限制规则（图像坐标：X=列、Y=行）
        /// </summary>
        public ObservableCollection<OutputRangeModel> OutputRanges
        {
            get => _outputRanges ?? (_outputRanges = new ObservableCollection<OutputRangeModel>()
            {
                new OutputRangeModel() { Name = "P1" },
                new OutputRangeModel() { Name = "P2" },
                new OutputRangeModel() { Name = "P3" },
            });
            set => Set(ref _outputRanges, value);
        }


        /// <summary>
        /// 上一次执行时各输出位对应的 _matchCoords 下标，-1 表示该位空（范围内没有结果）。
        /// 只在勾选「按坐标范围指定前 3 个输出位」且本次执行走过分组时非 null，用于输出 0 占位。
        /// </summary>
        [NonSerialized] private List<int> _rangeSlotMap;

        /// <summary>
        /// 上一次执行时各输出位是否命中（与 _rangeSlotMap 等长），用于在图像上把空框标红。
        /// </summary>
        [NonSerialized] private List<bool> _rangeSlotHit;

        /// <summary>范围参数改动后延迟重画，避免 NumericUpDown 每敲一个数字就整窗重绘</summary>
        [NonSerialized] private System.Windows.Threading.DispatcherTimer _rangeRedrawTimer;


        /// <summary>
        /// 学习中
        /// </summary>
        public bool IsStudying
        {
            get => _isStudying;
            set => Set(ref _isStudying, value);
        }

        private bool _ShowSearchRegion = true;

        /// <summary>
        /// 显示搜索区域
        /// </summary>
        public bool ShowSearchRegion
        {
            get => _ShowSearchRegion;
            set => Set(ref _ShowSearchRegion, value);
        }

        private bool _ShowResultContour = true;

        /// <summary>
        /// 显示结果轮廓
        /// </summary>
        public bool ShowResultContour
        {
            get => _ShowResultContour;
            set => Set(ref _ShowResultContour, value);
        }

        /// <summary> 模板图像 </summary>
        public HHandle ModelImage;


        /// <summary> 区域列表 </summary>
        public Dictionary<string, ROI> RoiList = new Dictionary<string, ROI>();

        private eSearchRegion _SearchRegionSource = eSearchRegion.矩形1;

        /// <summary>
        /// 搜索区域源
        /// </summary>
        public eSearchRegion SearchRegionSource
        {
            get => _SearchRegionSource;
            set => Set(ref _SearchRegionSource, value);
        }

        private string _InputImageLinkText;

        /// <summary>
        /// 输入图像链接文本
        /// </summary>
        public string InputImageLinkText
        {
            get => _InputImageLinkText;
            set
            {
                _InputImageLinkText = value;
                RaisePropertyChanged();
                GetDispImage(InputImageLinkText);
                if (DispImage != null && DispImage.IsInitialized())
                {
                    ShowHRoi();
                }
            }
        }

        private Rectangle1Model _Rectangle1SearchRegion;

        /// <summary>
        /// 搜索矩形1参数
        /// </summary>
        public Rectangle1Model Rectangle1SearchRegion
        {
            get
            {
                if (_Rectangle1SearchRegion == null)
                {
                    _Rectangle1SearchRegion = new Rectangle1Model();
                }

                return _Rectangle1SearchRegion;
            }
            set => Set(ref _Rectangle1SearchRegion, value);
        }

        /// <summary>
        /// 外部ROI链接
        /// </summary>
        private LinkVarModel<string> searchRegionLink;

        public LinkVarModel<string> SearchRegionLink
        {
            get => searchRegionLink ?? (searchRegionLink = new LinkVarModel<string>());
            set => Set(ref searchRegionLink, value);
        }


        private eModelType _ModelType;

        /// <summary>
        /// 模板类型
        /// </summary>
        public eModelType ModelType
        {
            get => _ModelType;
            set => Set(ref _ModelType, value);
        }

        private int _Levels = Model.TplParamSet.DefaultLevels;

        /// <summary>
        /// 金字塔层数
        /// </summary>
        public int Levels
        {
            get => _Levels;
            set => Set(ref _Levels, value);
        }

        [NonSerialized] private string[] _listLevel;
        public string[] ListLevel => _listLevel ?? (_listLevel = new[] { "Auto", "1", "2", "3", "4", "5" });

        private LinkVarModel _MathNum = new LinkVarModel() { Text = Model.TplParamSet.DefaultMathNum.ToString() };

        /// <summary>
        /// 匹配个数
        /// </summary>
        public LinkVarModel MathNum
        {
            get => _MathNum ?? new LinkVarModel() { Text = Model.TplParamSet.DefaultMathNum.ToString() };
            set => Set(ref _MathNum, value);
        }


        private double _MaxOverlap = Model.TplParamSet.DefaultMaxOverlap;

        /// <summary>
        /// 最大重叠
        /// </summary>
        public double MaxOverlap
        {
            get => _MaxOverlap;
            set => Set(ref _MaxOverlap, value);
        }

        private double _GreedDeg = Model.TplParamSet.DefaultGreedDeg;

        /// <summary>
        /// 贪心算法
        /// </summary>
        public double GreedDeg
        {
            get => _GreedDeg;
            set => Set(ref _GreedDeg, value);
        }

        /// <summary>
        /// 修改坐标
        /// </summary>
        public Coord_Info ChangeCoord = new Coord_Info();

        private double _MinScore = Model.TplParamSet.DefaultMinScore;

        /// <summary>
        /// 最小分数
        /// </summary>
        public double MinScore
        {
            get => _MinScore;
            set => Set(ref _MinScore, value);
        }

        [NonSerialized] private ObservableCollection<MathTemplateModel> _MathTemplateModels;

        public ObservableCollection<MathTemplateModel> MathTemplateModels
        {
            get
            {
                if (_MathTemplateModels == null)
                {
                    _MathTemplateModels = new ObservableCollection<MathTemplateModel>();
                }

                return _MathTemplateModels;
            }
            set => _MathTemplateModels = value;
        }

        [NonSerialized] public HXLDCont contour_xld; //无法反序列化！！！

        /// <summary>`
        /// 模板图片
        /// </summary>
        public HObject OutImage;

        /// <summary>
        /// 模板完整图片
        /// </summary>
        public HObject TemplateFullImage;


        /// <summary>
        /// 选取外部干涉区域图片
        /// </summary>
        public HObject CutImageDisable;

        /// <summary>
        /// 允许的重叠区域
        /// </summary>
        public int allowArea = 10;

        public int AllowArea
        {
            get => allowArea;
            set => allowArea = value;
        }

        string SearchRoiKey => ModuleParam.ModuleName + ROIDefine.Search;

        #region 多模板数据结构（步骤②：只搭结构，不改执行路径）

        // ===== 进 BinaryFormatter 的三个新字段 =====
        // 全部是旧版本软件能解析的类型：HHandle 是 HALCON 类型，string[]/string 是基础类型。
        // 旧版本读到会直接跳过，降级为只跑模板1，配方仍可打开。
        /// <summary>N 个模板句柄，下标 = 模板序号。TplModels[0] 与下面的 ModelImage 必须是同一引用。</summary>
        public HHandle[] TplModels;

        /// <summary>N 个模板名（冗余字段，名字以 TplConfigJson 为准；保留只为结构对齐，旧版本会跳过）。</summary>
        public string[] TplNames;

        /// <summary>其余全部参数的 JSON 数组，元素为 TplParamSet（只含基础类型）。</summary>
        public string TplConfigJson;

        // ===== 运行时层：不进配方 =====
        // 步骤②阶段 _params 只是"模板1参数"的镜像：ExeModule/EditViewModel 仍读写旧字段，
        // 好处是这一步的输出与改造前逐元素完全一致；步骤③④再把它切换成真正的多模板参数源。
        [NonSerialized] private TplParamSet[] _params;

        /// <summary>
        /// 惰性建立运行时参数数组。无 JSON（老配方）时用旧字段构造模板1；
        /// 有 JSON 时做一次"模板1 vs 旧字段"一致性校验，不一致一律以旧字段为准
        /// （旧版本软件只能读旧字段，双写不一致说明可能被旧版本保存过）。
        /// </summary>
        private TplParamSet[] EnsureRuntime()
        {
            if (_params != null && _params.Length == TplParamSet.MaxTemplateCount)
                return _params;

            var tpl1 = CaptureTemplateOne();

            var fromJson = TplParamSet.FromJson(TplConfigJson);
            if (fromJson != null && fromJson.Length > 0)
            {
                // 以旧字段为准：把模板1覆盖回 JSON 还原值，其余模板沿用 JSON。
                TplParamSet.CheckTemplateOne(fromJson[0], tpl1, ModuleParam.ModuleName);
                fromJson[0] = tpl1;
                _params = NormalizeParams(fromJson);
            }
            else
            {
                _params = NormalizeParams(new[] { tpl1 });
            }

            // ModelImage 与 TplModels[0] 同引用：老配方 TplModels 为 null，用 ModelImage 重建；
            // 新配方若两者都被反序列化出来，BinaryFormatter 的对象引用表应保持同一实例。
            if (TplModels == null || TplModels.Length == 0)
            {
                TplModels = new[] { ModelImage };
            }
            PromoteLegacyTemplates(_params);
            return _params;
        }

        /// <summary>
        /// 老配方（没有 Activated 字段）里已经存在并学过的模板，读进来 Activated 是 false，
        /// 会被模板列表过滤掉。这里按"已启用 / 有句柄 / 有学习框 / 有防干涉区"兜底标记为已新增，
        /// 保证升级后原有模板照旧显示；真正没动过的空槽位仍然保持不显示。
        /// </summary>
        private void PromoteLegacyTemplates(TplParamSet[] arr)
        {
            if (arr == null) return;
            for (int i = 1; i < arr.Length; i++)
            {
                var p = arr[i];
                if (p == null || p.Activated) continue;
                if (p.Enabled || p.HasTplRoi || p.HasOutRegion || HasTemplateHandle(i + 1))
                    p.Activated = true;
            }
        }

        /// <summary>固定补齐/截断到 MaxTemplateCount 项，并纠正 Id 与 Name。</summary>
        private static TplParamSet[] NormalizeParams(TplParamSet[] src)
        {
            var arr = new TplParamSet[TplParamSet.MaxTemplateCount];
            for (int i = 0; i < arr.Length; i++)
            {
                arr[i] = (i < src.Length && src[i] != null) ? src[i] : TplParamSet.Create(i + 1);
                arr[i].Id = i + 1;
                if (string.IsNullOrEmpty(arr[i].Name)) arr[i].Name = "模板" + (i + 1);
            }
            return arr;
        }

        /// <summary>模板区域（学习框）在 RoiList 里的 key：多模板共用同一个 key，几何各自存 JSON。</summary>
        private string TempletRoiKey => ModuleParam.ModuleName + ROIDefine.Templet;

        /// <summary>把界面上当前模板的学习框几何存进它自己那份参数（没有框时保持原值）。</summary>
        private void CaptureTplRoi(TplParamSet p)
        {
            if (p == null || RoiList == null) return;
            if (!RoiList.TryGetValue(TempletRoiKey, out ROI roi) || !(roi is ROIRectangle1 r1)) return;
            p.HasTplRoi = true;
            p.TplRow1 = r1.row1;
            p.TplCol1 = r1.col1;
            p.TplRow2 = r1.row2;
            p.TplCol2 = r1.col2;
            // 学习框变了，去重半径跟着重算（每个模板用自己框的对角线一半，不借用别人的）
            p.DedupRadius = TplParamSet.RadiusFromRoiBox(p.TplRow1, p.TplCol1, p.TplRow2, p.TplCol2);
        }

        /// <summary>区域是否真含内容：已初始化且至少一个图标对象（清空后的空区域 CountObj()==0）。</summary>
        private static bool HasRegionContent(HObject region)
        {
            try { return region != null && region.IsInitialized() && region.CountObj() > 0; }
            catch { return false; }
        }

        /// <summary>
        /// 切换模板/打开防干涉窗口时把该模板的学习框几何落到 RoiList（给预览裁剪、防干涉截图用），
        /// 但默认不向窗口注册交互 ROI —— 只有点【学习】时才在图像上显示学习框。
        /// </summary>
        private void SyncTplRoiGeometry(TplParamSet p)
        {
            if (p == null || !p.HasTplRoi) return;
            if (RoiList == null) RoiList = new Dictionary<string, ROI>();
            if (!RoiList.TryGetValue(TempletRoiKey, out ROI roi) || !(roi is ROIRectangle1 r1))
            {
                r1 = new ROIRectangle1(p.TplRow1, p.TplCol1, p.TplRow2, p.TplCol2);
                RoiList[TempletRoiKey] = r1;
            }
            else
            {
                r1.CreateRectangle1(p.TplRow1, p.TplCol1, p.TplRow2, p.TplCol2);
            }
        }

        /// <summary>
        /// 切换模板后把该模板的学习框还原到界面（同一个 key 覆盖重画）。
        /// 不还原的话，学模板 2 时拖动的框会让模板 1 的预览/建模板都用错区域。
        /// v10：只在点【学习】（IsStudying）时才在图像上画可拖拽的学习框；
        /// 平时切模板/开防干涉只静默更新几何，不显示学习框。
        /// </summary>
        private void ApplyTplRoi(TplParamSet p)
        {
            if (p == null || !p.HasTplRoi) return;
            SyncTplRoiGeometry(p);
            if (!IsStudying) return;
            var view = ModuleView as MatchingView;
            if (view == null || view.IsClosed || view.mWindowH == null) return;
            view.mWindowH.WindowH.genRect1(
                TempletRoiKey, p.TplRow1, p.TplCol1, p.TplRow2, p.TplCol2, ref RoiList);
        }

        /// <summary>摘掉图像窗口上的「学习框」交互 ROI（退出/取消学习时调用）；保留 RoiList 里的几何。</summary>
        private void HideTemplateLearnBox()
        {
            try
            {
                var view = ModuleView as MatchingView;
                if (view == null || view.IsClosed || view.mWindowH == null || view.mWindowH.WindowH == null)
                    return;
                // 只删除 TempletRoiKey 这一个交互 ROI：把活动 ROI 指到它再 removeActiveROI。
                // 传临时副本，避免把 RoiList 里该模板自己的几何一并删掉（预览裁剪还要用）。
                view.mWindowH.WindowH.setActiveRoi(TempletRoiKey);
                var dummy = new Dictionary<string, ROI>();
                view.mWindowH.WindowH.removeActiveROI(ref dummy);
            }
            catch { }
        }

        // ===== 每个模板自己的预览快照（只用于界面显示，不进配方）=====
        // 以前"模版设置"小窗只有一份 OutImage：学完模板2 就把模板1 那张顶掉，
        // 再切回模板1 只能靠"当前相机图 + 学习框重新裁剪"补救，框一旦不对画面就变空白，
        // 现场看起来就是"模板1 的图像消失了"。这里给每个模板各存一份裁剪图与轮廓，
        // 切模板直接还原自己那张，谁的图都不会被别人的学习过程冲掉。
        [NonSerialized] private Dictionary<int, HImage> _tplPreviewImages;
        [NonSerialized] private Dictionary<int, HObject> _tplPreviewContours;
        [NonSerialized] private Dictionary<int, HImage> _tplFullImages;
        [NonSerialized] private bool _tplPreviewSeeded;

        private Dictionary<int, HImage> TplPreviewImages
            => _tplPreviewImages ?? (_tplPreviewImages = new Dictionary<int, HImage>());
        private Dictionary<int, HObject> TplPreviewContours
            => _tplPreviewContours ?? (_tplPreviewContours = new Dictionary<int, HObject>());
        private Dictionary<int, HImage> TplFullImages
            => _tplFullImages ?? (_tplFullImages = new Dictionary<int, HImage>());

        /// <summary>存该模板学习时的整幅图像（防干涉窗口按它裁剪，各模板各用各的）。</summary>
        private void CacheFullImage(int tplId, HObject image)
        {
            if (tplId < 1 || image == null || !image.IsInitialized()) return;
            try
            {
                if (TplFullImages.TryGetValue(tplId, out var old) && old != null)
                    old.Dispose();
                TplFullImages[tplId] = new HImage(image).CopyImage();
            }
            catch (Exception ex)
            {
                Logger.AddLog(ModuleParam.ModuleName + "：缓存模板全图失败。" + ex.Message, eMsgType.Warn);
            }
        }

        /// <summary>取该模板学习时的整幅图像（没有则返回 null）。</summary>
        private HObject GetFullImage(int tplId)
        {
            try
            {
                if (_tplFullImages != null && _tplFullImages.TryGetValue(tplId, out var img)
                    && img != null && img.IsInitialized())
                    return new HImage(img).CopyImage();
            }
            catch { }
            return null;
        }

        /// <summary>
        /// 第一次进界面时把老配方里存着的 OutImage（模板1 的模板图）接进快照表。
        /// 必须在任何"学模板2"之前做，否则存的就是模板2 的图了。
        /// </summary>
        private void SeedTemplateOnePreviewIfNeeded()
        {
            if (_tplPreviewSeeded) return;
            _tplPreviewSeeded = true;
            try
            {
                if (OutImage != null && OutImage.IsInitialized())
                    TplPreviewImages[1] = new HImage(OutImage).CopyImage();
                if (contour_xld != null && contour_xld.IsInitialized())
                    TplPreviewContours[1] = contour_xld;
                // 老配方里存的 TemplateFullImage 就是模板1 学习时的整幅图
                if (TemplateFullImage != null && TemplateFullImage.IsInitialized())
                    TplFullImages[1] = new HImage(TemplateFullImage).CopyImage();
            }
            catch (Exception ex)
            {
                Logger.AddLog(ModuleParam.ModuleName + "：缓存模板1 预览失败。" + ex.Message, eMsgType.Warn);
            }
        }

        /// <summary>存该模板的预览图/轮廓（各持一份像素，避免与采集缓冲区共享内存）。</summary>
        private void CachePreview(int tplId, HObject image, HObject contour)
        {
            if (tplId < 1) return;
            try
            {
                if (image != null && image.IsInitialized())
                {
                    if (TplPreviewImages.TryGetValue(tplId, out var old) && old != null)
                        old.Dispose();
                    TplPreviewImages[tplId] = new HImage(image).CopyImage();
                }
                if (contour != null && contour.IsInitialized())
                    TplPreviewContours[tplId] = contour;
                else
                    TplPreviewContours.Remove(tplId);
            }
            catch (Exception ex)
            {
                Logger.AddLog(ModuleParam.ModuleName + "：缓存模板预览失败。" + ex.Message, eMsgType.Warn);
            }
        }

        /// <summary>取指定模板的预览图副本（没有快照返回 null）。</summary>
        private HObject GetPreviewImage(int tplId)
        {
            try
            {
                if (_tplPreviewImages != null
                    && _tplPreviewImages.TryGetValue(tplId, out var img)
                    && img != null && img.IsInitialized())
                    return new HImage(img).CopyImage();
            }
            catch { }
            return null;
        }

        /// <summary>把该模板自己的预览快照显示到"模版设置"小窗；没有快照返回 false。</summary>
        private bool TryShowCachedPreview(int tplId)
        {
            try
            {
                if (_tplPreviewImages == null
                    || !_tplPreviewImages.TryGetValue(tplId, out var img)
                    || img == null || !img.IsInitialized())
                    return false;

                OutImage = new HImage(img).CopyImage();
                HObject contour = null;
                if (_tplPreviewContours != null)
                    _tplPreviewContours.TryGetValue(tplId, out contour);
                contour_xld = contour as HXLDCont;

                var view = ModuleView as MatchingView;
                if (view != null && !view.IsClosed && view.mWindowH_Template != null)
                {
                    view.mWindowH_Template.Image = new HImage(img).CopyImage();
                    if (contour_xld != null && contour_xld.IsInitialized())
                        view.mWindowH_Template.WindowH.DispHobject(contour_xld, "green");
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.AddLog(ModuleParam.ModuleName + "：还原模板预览失败。" + ex.Message, eMsgType.Warn);
                return false;
            }
        }

        // ===== 每个模板自己的防干涉设置（各模板不共用）=====
        /// <summary>一次干涉判定需要的全部设置</summary>
        private struct OutSideSetting
        {
            public bool Has;
            public HObject Region;
            public double X;
            public double Y;
            public double Phi;
            public int Lower;
            public int Upper;
            public int Allow;
            public bool Reverse;
        }

        [NonSerialized] private Dictionary<int, HObject> _outRegionCache;
        private Dictionary<int, HObject> OutRegionCache
            => _outRegionCache ?? (_outRegionCache = new Dictionary<int, HObject>());

        private void InvalidateOutRegionCache(int tplId)
        {
            if (_outRegionCache == null) return;
            if (_outRegionCache.TryGetValue(tplId, out var r))
            {
                _outRegionCache.Remove(tplId);
                try { r?.Dispose(); } catch { }
            }
        }

        /// <summary>
        /// 取指定模板的干涉设置：
        /// 模板1 用 EditOutSideViewModel 上那份（老配方/旧版本软件通道，行为与改造前完全一致）；
        /// 模板2+ 用各自 JSON 里的行程编码，没设置过 = 该模板不判干涉（绝不借用别人的区域）。
        /// </summary>
        private OutSideSetting GetOutSideSetting(int tplId, TplParamSet tpl)
        {
            var s = new OutSideSetting();
            if (tplId <= 1)
            {
                var vm = EditOutSideViewModel;
                if (vm == null || !HasRegionContent(vm.FinalRegion)) return s;
                s.Has = true;
                s.Region = vm.FinalRegion;
                s.X = vm.MathCoord.X;
                s.Y = vm.MathCoord.Y;
                s.Phi = vm.MathCoord.Phi;
                s.Lower = vm.LowerValue;
                s.Upper = vm.UpperValue;
                s.Allow = vm.AllowArea;
                s.Reverse = vm.ReverseGray;
                return s;
            }

            if (tpl == null || !tpl.HasOutRegion) return s;

            if (!OutRegionCache.TryGetValue(tplId, out var region)
                || region == null || !region.IsInitialized())
            {
                region = TplParamSet.DecodeRegion(
                    tpl.OutRegionRows, tpl.OutRegionColBegins, tpl.OutRegionColEnds);
                if (region == null) return s;
                InvalidateOutRegionCache(tplId);
                OutRegionCache[tplId] = region;
            }

            s.Has = true;
            s.Region = region;
            s.X = tpl.OutMathX;
            s.Y = tpl.OutMathY;
            s.Phi = tpl.OutMathPhi;
            s.Lower = tpl.OutLowerValue;
            s.Upper = tpl.OutUpperValue;
            s.Allow = tpl.OutAllowArea;
            s.Reverse = tpl.OutReverseGray;
            return s;
        }


        /// <summary>从当前旧字段抓取"模板1"参数快照（步骤②：旧字段仍是唯一真实来源）。</summary>
        private TplParamSet CaptureTemplateOne()
        {
            var tpl = TplParamSet.Create(1);
            tpl.Enabled = true;
            tpl.ModelType = (int)ModelType;
            tpl.Levels = Levels;
            tpl.MinScore = MinScore;
            tpl.MaxOverlap = MaxOverlap;
            tpl.GreedDeg = GreedDeg;
            tpl.AllowArea = AllowArea;
            tpl.StartPhi = EditViewModel.StartPhi;
            tpl.EndPhi = EditViewModel.EndPhi;
            tpl.MinScale = EditViewModel.MinScale;
            tpl.MaxScale = EditViewModel.MaxScale;
            tpl.CompType = (int)EditViewModel.CompType;
            tpl.Optimization = (int)EditViewModel.Optimization;
            tpl.DrawShape = (int)EditViewModel.DrawShape;
            tpl.DrawSize = EditViewModel.DrawSize;
            tpl.Threshold = EditViewModel.Threshold;
            tpl.MinThreshold = EditViewModel.MinThreshold;
            tpl.MinLength = EditViewModel.MinLength;
            tpl.AngleStep = EditViewModel.AngleStep;
            tpl.ScaleStep = EditViewModel.ScaleStep;
            // 参考点：EditViewModel 的私有字段，用反射读，避免改动它的字段声明。
            tpl.ModelRefRow = GetPrivateDouble(EditViewModel, "_modelRefRow");
            tpl.ModelRefCol = GetPrivateDouble(EditViewModel, "_modelRefCol");
            var pts = EditViewModel.Points ?? new ObservableCollection<PointsParamModel>();
            tpl.PointIds = pts.Select(p => p.ID).ToArray();
            tpl.PointXs = pts.Select(p => p.PointX).ToArray();
            tpl.PointYs = pts.Select(p => p.PointY).ToArray();
            tpl.TemplateRoiKey = ModuleParam.ModuleName + ROIDefine.Templet;
            tpl.SearchRoiKey = SearchRoiKey;
            // 学习框几何：正在编辑模板 1 时取界面实时值；在模板 2/3/4 下保存时沿用已存的值，
            // 否则会把模板 1 的区域冲成模板 2 的框。
            if (_currentTplId == 1)
            {
                CaptureTplRoi(tpl);
            }
            else if (_params != null && _params.Length > 0 && _params[0] != null)
            {
                var p0 = _params[0];
                tpl.HasTplRoi = p0.HasTplRoi;
                tpl.TplRow1 = p0.TplRow1;
                tpl.TplCol1 = p0.TplCol1;
                tpl.TplRow2 = p0.TplRow2;
                tpl.TplCol2 = p0.TplCol2;
            }
            // 去重半径由学习框几何直接得出（老配方 JSON 里 DedupRadius 为 0 也能兜底算出来）
            if (tpl.HasTplRoi)
                tpl.DedupRadius = TplParamSet.RadiusFromRoiBox(tpl.TplRow1, tpl.TplCol1, tpl.TplRow2, tpl.TplCol2);
            return tpl;
        }

        private static double GetPrivateDouble(object obj, string fieldName)
        {
            if (obj == null) return 0;
            var f = obj.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) return 0;
            try { return Convert.ToDouble(f.GetValue(obj)); }
            catch { return 0; }
        }

        /// <summary>
        /// 保存配方前把旧字段同步进运行时数组并生成三个新字段。
        /// 由 [OnSerializing] 自动调用，不依赖外部保存入口。
        /// </summary>
        private void FlushRuntime()
        {
            var arr = EnsureRuntime();
            // 保存前把当前模板正在编辑的学习框几何抓进它自己那份参数
            if (_currentTplId > 1) CaptureTplRoi(arr[_currentTplId - 1]);
            // 模板1 快照：当前就在模板1 时取界面实时值，否则沿用 arr[0] 已存的几何
            arr[0] = CaptureTemplateOne();

            // 保留模板2/3/4 已学好的句柄，只确保 [0] 恒等于 ModelImage。
            // 步骤②只写单元素数组，多模板下会把其余句柄抹掉，必须在这里修掉。
            if (TplModels == null || TplModels.Length < TplParamSet.MaxTemplateCount)
            {
                var handles = new HHandle[TplParamSet.MaxTemplateCount];
                if (TplModels != null)
                    Array.Copy(TplModels, handles, Math.Min(TplModels.Length, handles.Length));
                TplModels = handles;
            }
            TplModels[0] = ModelImage;

            // OutImage 是老版本软件唯一认的"模板图片"字段：当前正在编辑模板2+ 时它已经被换成
            // 别的图了，保存前必须还原成模板1 的那张，否则旧版本打开会把模板2 的图当成模板1 的。
            // 注意：这里只临时换给序列化用，[OnSerialized] 会把运行现场换回当前模板的图，
            // 不能把运行态 OutImage 留在模板1 的图上（否则当前模板的轮廓会配着模板1 的图显示）。
            if (_currentTplId > 1)
            {
                if (!_tplPreviewSeeded) SeedTemplateOnePreviewIfNeeded();
                var tpl1Image = GetPreviewImage(1);
                var tpl1Full = GetFullImage(1);
                // 只有真的把老字段换成了模板1 的图才标记"保存后需要还原运行态"；
                // 否则（如当前就在模板1）保存结束后不能拿保存前的坏值/旧引用乱还原。
                if (tpl1Image != null || tpl1Full != null) _saveImageSwapped = true;
                if (tpl1Image != null) OutImage = tpl1Image;
                // 同理 TemplateFullImage 也是老版本的"模板全图"字段，保存时还原成模板1 的那张
                if (tpl1Full != null) TemplateFullImage = tpl1Full;
            }

            TplNames = arr.Select(p => p.Name).ToArray();
            TplConfigJson = TplParamSet.ToJson(arr);
        }

        // 保存时临时挂给老字段的模板1 图像，以及保存前的运行态引用（不进配方）
        [NonSerialized] private HObject _runtimeOutImageBeforeSave;
        [NonSerialized] private HObject _runtimeFullImageBeforeSave;
        [NonSerialized] private bool _saveImageSwapped;

        /// <summary>兜底：保存前把残留的未初始化图标对象清成 null，避免 HALCON #4056 serialize_object。</summary>
        private void SanitizeIconicForSave()
        {
            try { if (OutImage != null && !OutImage.IsInitialized()) OutImage = null; } catch { OutImage = null; }
            try { if (TemplateFullImage != null && !TemplateFullImage.IsInitialized()) TemplateFullImage = null; } catch { TemplateFullImage = null; }
            try { if (CutImageDisable != null && !CutImageDisable.IsInitialized()) CutImageDisable = null; } catch { CutImageDisable = null; }
            // 句柄同理：学模板中途失败时 TplModels 槽位可能是未初始化的 HShapeModel/HNCCModel，
            // 保存前清成 null，避免保存也跟着报 HALCON 序列化错
            try { if (ModelImage != null && !ModelImage.IsInitialized()) ModelImage = null; } catch { ModelImage = null; }
            try
            {
                if (TplModels != null)
                {
                    for (int i = 0; i < TplModels.Length; i++)
                    {
                        var h = TplModels[i];
                        if (h != null && !h.IsInitialized()) TplModels[i] = null;
                    }
                    TplModels[0] = ModelImage;
                }
            }
            catch { }
        }

        [OnSerializing]
        internal void OnSerializingForMultiTemplate(StreamingContext context)
        {
            _runtimeOutImageBeforeSave = OutImage;
            _runtimeFullImageBeforeSave = TemplateFullImage;
            _saveImageSwapped = false;
            try
            {
                FlushRuntime();
                SanitizeIconicForSave();
            }
            catch (Exception ex)
            {
                Logger.AddLog("模板匹配：保存多模板数据结构失败，将按单模板保存。"
                    + ex.ToString(), eMsgType.Warn);
            }
        }

        [OnSerialized]
        internal void OnSerializedForMultiTemplate(StreamingContext context)
        {
            if (!_saveImageSwapped) return;
            _saveImageSwapped = false;
            try
            {
                // 把保存时临时换成模板1 的副本换回运行现场（当前模板的图），并释放临时副本；
                // 之后再次打开界面/切模板都按当前模板自己的图+轮廓显示，不会图与轮廓对不上。
                if (!ReferenceEquals(OutImage, _runtimeOutImageBeforeSave))
                {
                    var temp = OutImage;
                    OutImage = _runtimeOutImageBeforeSave;
                    try { temp?.Dispose(); } catch { }
                }
                if (!ReferenceEquals(TemplateFullImage, _runtimeFullImageBeforeSave))
                {
                    var tempFull = TemplateFullImage;
                    TemplateFullImage = _runtimeFullImageBeforeSave;
                    try { tempFull?.Dispose(); } catch { }
                }
            }
            finally
            {
                _runtimeOutImageBeforeSave = null;
                _runtimeFullImageBeforeSave = null;
            }
        }

        [OnDeserialized]
        internal void OnDeserializedForMultiTemplate(StreamingContext context)
        {
            // _params 带 [NonSerialized]，反序列化后必为 null；EnsureRuntime() 会在首次访问时重建。
            _params = null;
            // [NonSerialized] 字段的初始化器在反序列化后不会执行，_currentTplId 不兜底就是 0：
            // 所有模板1 分支都会走错（保存时 CaptureTemplateOne 还会拿不到模板1 的学习框/参数）。
            _currentTplId = 1;
            _isStudying = false;
            // 各模板的预览/全图/干涉区域缓存都是运行时数据，反序列化后一律重来
            _tplPreviewImages = null;
            _tplPreviewContours = null;
            _tplFullImages = null;
            _tplPreviewSeeded = false;
            _outRegionCache = null;
            // 跨模板去重参数已进配方（CrossTplDedupMode / CrossTplDedupRadiusCoeff）。
            // 老配方流里没有这两个字段，反序列化后是 0（不跑字段初始化器），必须兜底成
            // 「启用 + 0.5」，否则升级后老配方的去重会被静默关掉、识别结果变多。
            if (CrossTplDedupMode != 2) CrossTplDedupMode = 1;
            if (CrossTplDedupRadiusCoeff <= 0) CrossTplDedupRadiusCoeff = 0.5;
        }

        // ===== 步骤④：模板列表与当前模板编辑（运行时，不进配方）=====
        // 参数本体进 JSON（TplConfigJson），这里只维护"当前选中哪个模板"和界面列表。
        // 旧字段（Levels/MinScore/...）永远是模板1的真实来源，老配方逐元素一致由此保证。
        [NonSerialized] private int _currentTplId = 1;

        /// <summary>当前正在编辑的模板序号（1 起）。只影响界面编辑，不改变执行路径。</summary>
        public int CurrentTplId
        {
            get => _currentTplId;
            set
            {
                if (value < 1 || value > TplParamSet.MaxTemplateCount || value == _currentTplId) return;
                var arr = EnsureRuntime();
                int oldIndex = Math.Max(0, Math.Min(_currentTplId - 1, arr.Length - 1));
                // 切走前：先存当前模板的编辑结果，再把界面上这个学习框记到它名下
                CommitCurrentParam();
                CaptureTplRoi(arr[oldIndex]);

                Set(ref _currentTplId, value);
                foreach (var it in TplItems) it.IsCurrent = (it.Id == value);
                NotifyCurrentTemplateChanged();
                try
                {
                    // 切过来：还原该模板自己的学习框，再按它裁剪预览
                    ApplyTplRoi(arr[value - 1]);
                    ShowTemp();
                }
                catch { /* 未学习/无图时保持原预览 */ }
            }
        }

        [NonSerialized] private ObservableCollection<TplItemModel> _tplItems;

        /// <summary>模板列表，供界面显示/选中/勾选启用。</summary>
        public ObservableCollection<TplItemModel> TplItems
        {
            get => _tplItems ?? (_tplItems = new ObservableCollection<TplItemModel>());
        }

        /// <summary>当前模板的参数对象（模板1返回旧字段快照）。</summary>
        private TplParamSet CurrentParam()
        {
            var arr = EnsureRuntime();
            int i = Math.Max(0, Math.Min(_currentTplId - 1, arr.Length - 1));
            if (i == 0) arr[0] = CaptureTemplateOne();
            return arr[i];
        }

        /// <summary>当前正在编辑的模板句柄：模板1用 ModelImage，模板2+用 TplModels[id-1]。
        /// setter 同步写回对应槽位，保证 ExeModule 取到的句柄与编辑窗口一致。</summary>
        public HHandle WorkModel
        {
            get
            {
                if (_currentTplId <= 1) return ModelImage;
                int i = _currentTplId - 1;
                return (TplModels != null && i < TplModels.Length) ? TplModels[i] : null;
            }
            set
            {
                if (_currentTplId <= 1)
                {
                    ModelImage = value;
                    if (TplModels != null && TplModels.Length > 0) TplModels[0] = value;
                    return;
                }
                int i = _currentTplId - 1;
                if (TplModels == null || TplModels.Length <= i)
                {
                    var handles = new HHandle[TplParamSet.MaxTemplateCount];
                    if (TplModels != null)
                        Array.Copy(TplModels, handles, Math.Min(TplModels.Length, handles.Length));
                    TplModels = handles;
                }
                TplModels[i] = value;
            }
        }

        /// <summary>
        /// 建模板成功后把当前模板参数与句柄落到运行时数组。
        /// 模板1 恒写 ModelImage（老配方通道）；模板2+ 写 TplModels[id-1]。
        /// 角度补偿相关字段（ModeX/Y/Phi）不写，保持初始状态。
        /// </summary>
        private void CommitLearnedTemplate()
        {
            var arr = EnsureRuntime();
            CommitCurrentParam();
            // 本次学习用的学习框归到该模板名下，切换模板时才能各还原各的框
            CaptureTplRoi(arr[Math.Max(0, Math.Min(_currentTplId - 1, arr.Length - 1))]);
            if (_currentTplId == 1)
            {
                TplModels[0] = ModelImage;
                arr[0] = CaptureTemplateOne();
            }
            else
            {
                int i = _currentTplId - 1;
                if (TplModels == null || TplModels.Length <= i)
                {
                    var handles = new HHandle[TplParamSet.MaxTemplateCount];
                    if (TplModels != null)
                        Array.Copy(TplModels, handles, Math.Min(TplModels.Length, handles.Length));
                    TplModels = handles;
                }
                TplModels[i] = WorkModel;
                arr[i].Enabled = true;
                // 参数已在 Cur* 转发属性里实时写入 TplParamSet，这里不再用 EditViewModel 旧字段覆盖
                // （旧字段恒为模板1的值，覆盖会把模板1参数抄到模板2）。
            }
            RefreshTplItems();
        }

        /// <summary>把 EditViewModel 里的建模板参数抓进指定模板参数（角度字段跳过）。</summary>
        private void CaptureEditorToParam(TplParamSet p)
        {
            if (p == null) return;
            p.StartPhi = EditViewModel.StartPhi;
            p.EndPhi = EditViewModel.EndPhi;
            p.MinScale = EditViewModel.MinScale;
            p.MaxScale = EditViewModel.MaxScale;
            p.CompType = (int)EditViewModel.CompType;
            p.Optimization = (int)EditViewModel.Optimization;
            p.DrawShape = (int)EditViewModel.DrawShape;
            p.DrawSize = EditViewModel.DrawSize;
            p.Threshold = EditViewModel.Threshold;
            p.MinThreshold = EditViewModel.MinThreshold;
            p.MinLength = EditViewModel.MinLength;
            p.AngleStep = EditViewModel.AngleStep;
            p.ScaleStep = EditViewModel.ScaleStep;
            var pts = EditViewModel.Points ?? new ObservableCollection<PointsParamModel>();
            p.PointIds = pts.Select(x => x.ID).ToArray();
            p.PointXs = pts.Select(x => x.PointX).ToArray();
            p.PointYs = pts.Select(x => x.PointY).ToArray();
            p.ModelRefRow = GetPrivateDouble(EditViewModel, "_modelRefRow");
            p.ModelRefCol = GetPrivateDouble(EditViewModel, "_modelRefCol");
            p.ModelType = (int)ModelType;
            p.TemplateRoiKey = ModuleParam.ModuleName + ROIDefine.Templet;
        }

        /// <summary>给 EditViewModel 用：模板1返回 null（表示用自身字段），模板2+返回各自参数。</summary>
        internal TplParamSet CurrentParamForEdit()
        {
            return _currentTplId == 1 ? null : CurrentParam();
        }

        /// <summary>把当前模板参数写回运行时数组（模板1以旧字段为准）。</summary>
        private void CommitCurrentParam()
        {
            var arr = EnsureRuntime();
            int i = Math.Max(0, Math.Min(_currentTplId - 1, arr.Length - 1));
            if (i == 0)
                arr[0] = CaptureTemplateOne();
        }

        /// <summary>重建模板列表并刷新"当前"高亮，不改任何参数。
        /// 只列已新增的模板（模板1 恒有）；没被【新增】/【复制】占用过的空槽位不显示。</summary>
        public void RefreshTplItems()
        {
            var arr = EnsureRuntime();
            var items = TplItems;
            items.Clear();
            for (int i = 0; i < arr.Length; i++)
            {
                var p = arr[i];
                if (p == null) continue;
                if (i > 0 && !p.Activated) continue;
                bool learned = HasTemplateHandle(i + 1);
                items.Add(new TplItemModel
                {
                    Id = i + 1,
                    Name = string.IsNullOrEmpty(p.Name) ? "模板" + (i + 1) : p.Name,
                    Enabled = p.Enabled,
                    Learned = learned,
                    IsCurrent = (i + 1) == _currentTplId,
                    TypeText = ((eModelType)p.ModelType).ToString(),
                    MinScore = p.MinScore
                });
            }
            // 列表重建会让 ListBox 丢掉选中项，这里把选中态推回绑定，
            // 避免界面自动选到第一项（模板1）而触发一次切换。
            RaisePropertyChanged(nameof(CurrentTplId));
        }

        private bool HasTemplateHandle(int tplId)
        {
            var h = GetTemplateHandle(tplId);
            return h != null && h.IsInitialized();
        }

        /// <summary>切换当前模板：先把当前编辑结果存回旧字段/JSON，再通知界面刷新绑定。</summary>
        public void SelectTemplate(int tplId)
        {
            if (tplId < 1 || tplId > TplParamSet.MaxTemplateCount) return;
            CurrentTplId = tplId;
            RefreshTplItems();
        }

        /// <summary>切换模板后必须通知所有转发属性重绑，否则界面还显示上一个模板的值。</summary>
        private void NotifyCurrentTemplateChanged()
        {
            foreach (var name in CurrentParamNames)
                RaisePropertyChanged(name);
            if (_editViewModel != null)
                _editViewModel.NotifyCurrentTemplateChanged();
        }

        private static readonly string[] CurrentParamNames =
        {
            "CurLevels", "CurMinScore", "CurMaxOverlap", "CurGreedDeg", "CurAllowArea",
            "CurModelType", "CurMathNum", "CurStartPhi", "CurEndPhi", "CurMinScale",
            "CurMaxScale", "CurCompType", "CurOptimization", "CurDrawShape", "CurDrawSize",
            "CurThreshold", "CurMinThreshold", "CurMinLength", "CurAngleStep", "CurScaleStep"
        };

        /// <summary>新增模板：填到第一个空位，默认停用（未学习）。</summary>
        private void AddTemplate()
        {
            CommitCurrentParam();
            var arr = EnsureRuntime();
            // 模板1 是老配方通道，不能被新增占用；从下标 1 找空位
            // 空位 = 从没被新增/复制占用过（Activated=false）的槽位；已删除的模板也算空位
            int slot = 1;
            for (; slot < arr.Length; slot++)
                if (arr[slot] == null || !arr[slot].Activated) break;
            if (slot >= arr.Length)
            {
                MessageView.Ins.MessageBoxShow("最多支持 4 个模板，请先删除已有模板！");
                return;
            }
            arr[slot] = TplParamSet.Create(slot + 1);
            arr[slot].Activated = true;
            // 新模板沿用模块当前的模板类型（灰度模块新建出来就该是灰度模板，否则学不出来）
            arr[slot].ModelType = (int)ModelType;
            // 匹配分数/贪婪度/最大重叠是模板级参数：新增模板先沿用模板1 的值，
            // 之后各改各的（Cur* 按当前模板转发，互不影响）。匹配个数/查找超时是模块级共用，不在这里动。
            var tpl1Ref = CaptureTemplateOne();
            arr[slot].MinScore = tpl1Ref.MinScore;
            arr[slot].GreedDeg = tpl1Ref.GreedDeg;
            arr[slot].MaxOverlap = tpl1Ref.MaxOverlap;
            arr[slot].Enabled = false;
            SelectTemplate(slot + 1);
            Logger.AddLog(ModuleParam.ModuleName + "：已新增模板" + (slot + 1) + "，请重新学习。");
        }

        /// <summary>复制当前模板参数到下一个空位（句柄不复制，需重新学习）。</summary>
        private void CopyTemplate()
        {
            CommitCurrentParam();
            var arr = EnsureRuntime();
            int slot = -1;
            for (int i = 1; i < arr.Length; i++)
                if (arr[i] == null || !arr[i].Activated) { slot = i; break; }
            if (slot < 0)
            {
                MessageView.Ins.MessageBoxShow("没有空位可复制（最多 4 个模板）！");
                return;
            }
            var src = arr[_currentTplId - 1];
            var copy = TplParamSet.Create(slot + 1);
            if (src != null)
            {
                copy.ModelType = src.ModelType;
                copy.Levels = src.Levels;
                copy.MinScore = src.MinScore;
                copy.MaxOverlap = src.MaxOverlap;
                copy.GreedDeg = src.GreedDeg;
                copy.AllowArea = src.AllowArea;
                copy.StartPhi = src.StartPhi;
                copy.EndPhi = src.EndPhi;
                copy.MinScale = src.MinScale;
                copy.MaxScale = src.MaxScale;
                copy.CompType = src.CompType;
                copy.Optimization = src.Optimization;
                copy.DrawShape = src.DrawShape;
                copy.DrawSize = src.DrawSize;
                copy.Threshold = src.Threshold;
                copy.MinThreshold = src.MinThreshold;
                copy.MinLength = src.MinLength;
                copy.AngleStep = src.AngleStep;
                copy.ScaleStep = src.ScaleStep;
                copy.PointIds = (int[])src.PointIds.Clone();
                copy.PointXs = (double[])src.PointXs.Clone();
                copy.PointYs = (double[])src.PointYs.Clone();
            }
            copy.Enabled = false;
            copy.Activated = true;
            arr[slot] = copy;
            SelectTemplate(slot + 1);
            Logger.AddLog(ModuleParam.ModuleName + "：已复制模板" + _currentTplId + "到模板" + (slot + 1) + "，请重新学习。");
        }

        /// <summary>删除当前模板：模板1不可删（老配方通道），只清空参数与句柄。</summary>
        private void DeleteTemplate()
        {
            if (_currentTplId == 1)
            {
                MessageView.Ins.MessageBoxShow("模板1不能删除！");
                return;
            }
            var arr = EnsureRuntime();
            arr[_currentTplId - 1] = TplParamSet.Create(_currentTplId);
            // 删除即从模板列表消失（Activated=false），该槽位之后可被【新增】重新占用
            arr[_currentTplId - 1].Activated = false;
            arr[_currentTplId - 1].ModelType = (int)ModelType;
            // 删掉重建等同"新增"：匹配分数/贪婪度/最大重叠仍先沿用模板1（各模板独立存储）
            var tpl1Ref = CaptureTemplateOne();
            arr[_currentTplId - 1].MinScore = tpl1Ref.MinScore;
            arr[_currentTplId - 1].GreedDeg = tpl1Ref.GreedDeg;
            arr[_currentTplId - 1].MaxOverlap = tpl1Ref.MaxOverlap;
            arr[_currentTplId - 1].Enabled = false;
            if (TplModels != null && TplModels.Length >= _currentTplId)
                TplModels[_currentTplId - 1] = null;
            // 该模板的干涉区域/预览快照一起清掉，避免删了又新增时把旧的区域带回来
            InvalidateOutRegionCache(_currentTplId);
            try
            {
                if (_tplPreviewImages != null && _tplPreviewImages.TryGetValue(_currentTplId, out var img))
                {
                    _tplPreviewImages.Remove(_currentTplId);
                    img?.Dispose();
                }
                _tplPreviewContours?.Remove(_currentTplId);
                if (_tplFullImages != null && _tplFullImages.TryGetValue(_currentTplId, out var full))
                {
                    _tplFullImages.Remove(_currentTplId);
                    full?.Dispose();
                }
            }
            catch { }
            Logger.AddLog(ModuleParam.ModuleName + "：已删除模板" + _currentTplId + "。");
            SelectTemplate(1);
        }

        /// <summary>勾选启用：只有已学习的模板才允许启用；模板1恒启用。</summary>
        private void ToggleTemplateEnabled()
        {
            if (_currentTplId == 1) return;
            var arr = EnsureRuntime();
            var p = arr[_currentTplId - 1];
            if (p == null) return;
            var item = TplItems.FirstOrDefault(x => x.Id == _currentTplId);
            if (!p.Enabled && !HasTemplateHandle(_currentTplId))
            {
                // 勾选被拒：把界面勾选状态压回实际值，不能留一个"看起来已启用"的假象
                item?.RefreshEnabled();
                MessageView.Ins.MessageBoxShow("请先学习该模板再启用！");
                return;
            }
            p.Enabled = !p.Enabled;
            // 只更新这一项，不重建整个列表：重建会让 ListBox 丢选中项，
            // 进而把当前模板顶回模板1（表现为"选回模板1后画面被换掉"）。
            if (item != null) item.Enabled = p.Enabled;
            Logger.AddLog(ModuleParam.ModuleName + "：模板" + _currentTplId +
                (p.Enabled ? "已启用。" : "已停用。"));
        }

        // ---- 查找参数转发：模板1读写旧字段，模板2+读写自己的 TplParamSet ----
        public int CurLevels
        {
            get => _currentTplId == 1 ? Levels : CurrentParam().Levels;
            set
            {
                if (_currentTplId == 1) Levels = value;
                else { CurrentParam().Levels = value; RaisePropertyChanged(nameof(CurLevels)); }
            }
        }

        public double CurMinScore
        {
            get => _currentTplId == 1 ? MinScore : CurrentParam().MinScore;
            set
            {
                if (_currentTplId == 1) MinScore = value;
                else { CurrentParam().MinScore = value; RaisePropertyChanged(nameof(CurMinScore)); }
            }
        }

        public double CurMaxOverlap
        {
            get => _currentTplId == 1 ? MaxOverlap : CurrentParam().MaxOverlap;
            set
            {
                if (_currentTplId == 1) MaxOverlap = value;
                else { CurrentParam().MaxOverlap = value; RaisePropertyChanged(nameof(CurMaxOverlap)); }
            }
        }

        public double CurGreedDeg
        {
            get => _currentTplId == 1 ? GreedDeg : CurrentParam().GreedDeg;
            set
            {
                if (_currentTplId == 1) GreedDeg = value;
                else { CurrentParam().GreedDeg = value; RaisePropertyChanged(nameof(CurGreedDeg)); }
            }
        }

        public int CurAllowArea
        {
            get => _currentTplId == 1 ? AllowArea : CurrentParam().AllowArea;
            set
            {
                if (_currentTplId == 1) AllowArea = value;
                else { CurrentParam().AllowArea = value; RaisePropertyChanged(nameof(CurAllowArea)); }
            }
        }

        public eModelType CurModelType
        {
            get => _currentTplId == 1 ? ModelType : (eModelType)CurrentParam().ModelType;
            set
            {
                if (_currentTplId == 1) ModelType = value;
                else { CurrentParam().ModelType = (int)value; RaisePropertyChanged(nameof(CurModelType)); }
            }
        }

        // 匹配个数是模块级链接变量（含链接表达式），按模块共用，不跟模板走。
        public LinkVarModel CurMathNum => MathNum;

        // ---- 步骤③：跨模板去重参数（进配方，界面在参数页可调）----
        // 用 int 而不是 bool 存开关：BinaryFormatter 反序列化不跑字段初始化器，老配方流里没有这个
        // 字段时读出 0（bool 则读出 false），会把老配方的去重静默关掉、识别结果变多。
        // 因此 0 = 旧配方未设置（按启用处理），1 = 启用，2 = 停用。
        public int CrossTplDedupMode = 1;

        /// <summary>去重半径系数（进配方）：距离 &lt; 系数 × min(两模板半径) 视为同一目标。
        /// 老配方没有该字段时为 0，按 0.5 处理（与改造前默认一致）。</summary>
        public double CrossTplDedupRadiusCoeff = 0.5;

        /// <summary>跨模板去重开关，默认开。只在「不同模板」之间判重，同模板内部交给 MaxOverlap。</summary>
        public bool EnableCrossTplDedup
        {
            get => CrossTplDedupMode != 2;
            set
            {
                CrossTplDedupMode = value ? 1 : 2;
                RaisePropertyChanged(nameof(EnableCrossTplDedup));
            }
        }

        /// <summary>去重系数：距离 &lt; 系数 × min(两模板半径) 视为同一目标，保留分数高的。</summary>
        public double CrossTplDedupCoeff
        {
            get => CrossTplDedupRadiusCoeff > 0 ? CrossTplDedupRadiusCoeff : 0.5;
            set
            {
                double v = (double.IsNaN(value) || value <= 0) ? 0.5 : value;
                if (Math.Abs(CrossTplDedupRadiusCoeff - v) < 1e-12) return;
                CrossTplDedupRadiusCoeff = v;
                RaisePropertyChanged(nameof(CrossTplDedupCoeff));
            }
        }

        /// <summary>带模板标签的匹配点。字段名 X/Y/Phi/Score/Scale/Status 与 Coord_Info 一致，
        /// SortHelper 用 typeof(T).GetField 按名取值，因此可直接复用现有排序/分组算法。</summary>
        private class MatchHit
        {
            public bool Status;
            public double Y, X, Phi, Score, Scale;
            public Coord_Info Coord;
            public int TplId;           // 1 起
            public string TplName;
            public double Radius;       // 该模板的去重半径（<=0 表示未知，不参与判重）
            public double ModePhi;      // 该模板建模板时的参考角度，做角度补偿用

            public MatchHit(Coord_Info c, int tplId, string tplName, double radius, double modePhi)
            {
                Coord = c;
                Status = c.Status;
                X = c.X; Y = c.Y; Phi = c.Phi; Score = c.Score; Scale = c.Scale;
                TplId = tplId; TplName = tplName; Radius = radius; ModePhi = modePhi;
            }

            /// <summary>画轮廓时的安全缩放，语义同 Coord_Info.ScaleOrOne。</summary>
            public double ScaleOrOne { get { return (Scale > 0.05 && Scale < 20) ? Scale : 1.0; } }
        }

        /// <summary>
        /// 取本次执行用的模板参数数组。模板1每次都用旧字段刷新（老配方逐元素一致的前提），
        /// 并把句柄数组补齐/对齐：TplModels[0] 恒等于 ModelImage。
        /// </summary>
        private TplParamSet[] GetExecutionTemplates()
        {
            var arr = EnsureRuntime();
            arr[0] = CaptureTemplateOne();

            if (TplModels == null || TplModels.Length < TplParamSet.MaxTemplateCount)
            {
                var handles = new HHandle[TplParamSet.MaxTemplateCount];
                if (TplModels != null)
                    Array.Copy(TplModels, handles, Math.Min(TplModels.Length, handles.Length));
                TplModels = handles;
            }
            TplModels[0] = ModelImage;
            return arr;
        }

        private HHandle GetTemplateHandle(int tplId)
        {
            if (tplId <= 1) return ModelImage;
            int i = tplId - 1;
            return (TplModels != null && i < TplModels.Length) ? TplModels[i] : null;
        }

        /// <summary>
        /// 模板去重半径 = 该模板自己学习区域外接框对角线的一半。
        /// 优先用建模板时存进 JSON 的值；老配方（DedupRadius=0）按该模板自己的学习框几何兜底算并缓存，
        /// 模板2+ 没存学习框的再退回形状模板轮廓外接框；模板1 最后才退回 RoiList 里的学习框。
        /// 【注意】以前只给模板1 兜底算，模板2/3/4 恒返回 0 → DedupAcrossTemplates 里
        /// "半径<=0 不判重"把跨模板点全跳过，界面开了去重也完全没效果。
        /// </summary>
        private double GetTemplateRadius(int tplId, TplParamSet tpl)
        {
            if (tpl != null && tpl.DedupRadius > 0) return tpl.DedupRadius;

            double radius = 0;
            if (tpl != null && tpl.HasTplRoi)
                radius = TplParamSet.RadiusFromRoiBox(tpl.TplRow1, tpl.TplCol1, tpl.TplRow2, tpl.TplCol2);

            // 老配方可能没存学习框几何：模板2+ 用自己句柄的轮廓外接框兜底
            if (radius <= 0 && tplId > 1)
            {
                try
                {
                    if (GetTemplateHandle(tplId) is HShapeModel shapeModel)
                    {
                        HXLDCont contours = shapeModel.GetShapeModelContours(1);
                        try
                        {
                            HOperatorSet.SmallestRectangle1Xld(contours, out HTuple rr1, out HTuple cc1,
                                out HTuple rr2, out HTuple cc2);
                            radius = TplParamSet.RadiusFromRoiBox(rr1.D, cc1.D, rr2.D, cc2.D);
                        }
                        finally { contours.Dispose(); }
                    }
                }
                catch { radius = 0; }
            }

            // 模板1 最后退回界面 RoiList 里的学习框
            if (radius <= 0 && tplId == 1)
            {
                string key = ModuleParam.ModuleName + ROIDefine.Templet;
                if (RoiList != null && RoiList.ContainsKey(key))
                {
                    try
                    {
                        var region = RoiList[key].GetRegion();
                        try
                        {
                            region.SmallestRectangle1(out HTuple r1, out HTuple c1, out HTuple r2, out HTuple c2);
                            radius = TplParamSet.RadiusFromRoiBox(r1.D, c1.D, r2.D, c2.D);
                        }
                        finally { region.Dispose(); }
                    }
                    catch { radius = 0; }
                }
            }

            if (radius > 0 && tpl != null) tpl.DedupRadius = radius;
            return radius; // 半径未知：该模板不参与判重，避免误删
        }

        /// <summary>取模板的参考点（画十字用）。模板1沿用 EditViewModel.Points 保证老行为，其余用 JSON 平行数组。</summary>
        private (bool has, double dx, double dy) GetTemplateCrossDelta(int tplId, TplParamSet tpl)
        {
            if (tplId <= 1)
            {
                var pts = EditViewModel.Points;
                if (pts != null && pts.Count > 0)
                    return (true, pts[1].PointX - pts[0].PointX, pts[1].PointY - pts[0].PointY);
                return (false, 0, 0);
            }
            double[] xs = tpl != null ? tpl.PointXs : null;
            double[] ys = tpl != null ? tpl.PointYs : null;
            if (xs != null && ys != null && xs.Length >= 2 && ys.Length >= 2)
                return (true, xs[1] - xs[0], ys[1] - ys[0]);
            return (false, 0, 0);
        }

        /// <summary>
        /// 跨模板去重：只比较来自不同模板的点；距离 &lt; coeff × min(半径) 判为同一目标，
        /// 保留 Score 高的（同分保留模板号小的）。O(M²)，M 通常很小。
        /// </summary>
        private static List<MatchHit> DedupAcrossTemplates(List<MatchHit> hits, double coeff)
        {
            if (hits == null || hits.Count < 2) return hits;
            var keep = new bool[hits.Count];
            for (int i = 0; i < hits.Count; i++) keep[i] = true;

            for (int i = 0; i < hits.Count; i++)
            {
                if (!keep[i]) continue;
                var a = hits[i];
                for (int j = i + 1; j < hits.Count; j++)
                {
                    if (!keep[j]) continue;
                    var b = hits[j];
                    if (a.TplId == b.TplId) continue;          // 同模板内部由 MaxOverlap 处理
                    if (a.Radius <= 0 || b.Radius <= 0) continue; // 半径未知，不误删
                    double dx = a.X - b.X, dy = a.Y - b.Y;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    double r = Math.Min(a.Radius, b.Radius);
                    if (dist >= coeff * r) continue;

                    // 保留 Score 高的；同分保留模板号小的
                    bool aWins = a.Score > b.Score || (Math.Abs(a.Score - b.Score) < 1e-9 && a.TplId <= b.TplId);
                    if (aWins) keep[j] = false;
                    else { keep[i] = false; break; }
                }
            }

            var result = new List<MatchHit>(hits.Count);
            for (int i = 0; i < hits.Count; i++)
                if (keep[i]) result.Add(hits[i]);
            return result;
        }

        #endregion

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();

            // 老配方里存着的 OutImage 就是模板1 的模板图：进界面先接进快照表，
            // 之后学模板2 不会再把它覆盖掉（界面要能随时切回模板1 的那张图）。
            SeedTemplateOnePreviewIfNeeded();
            RefreshTplItems();
            var view = ModuleView as MatchingView;

            if (view == null) return;
            ClosedView = true;
            // 范围参数一改就重画图像上的 P1/P2/P3 框（窗口可能重开，这里每次都重新挂一遍避免重复订阅）
            AttachRangeWatchers();
            if (view.mWindowH == null)
            {
                view.mWindowH = new VMHWindowControl();
                view.winFormHost.Child = view.mWindowH;
            }

            if (view.mWindowH_Template == null)
            {
                view.mWindowH_Template = new VMHWindowControl();
                view.winFormHost1.Child = view.mWindowH_Template;
            }

            if (DispImage == null || !DispImage.IsInitialized())
            {
                SetDefaultLink();
                if (InputImageLinkText == null)
                    return;
            }

            GetDispImage(InputImageLinkText);
            view.mWindowH.DispObj(DispImage);
            if (DispImage != null && DispImage.IsInitialized())
            {
                view.mWindowH.hControl.MouseUp += HControl_MouseUp;
                view.mWindowH.hControl.MouseMove += HControl_MouseMove;
                view.mWindowH.hControl.MouseWheel += HControl_MouseWheel;
                ClearRoiAndText();
                ShowHText();
                ShowHRoi();
                // 学习框的老配方几何：界面刚建好 ROI 时补抓一次，否则模板1 没有自己的框，
                // 学完模板2 再切回来就用到了模板2 的框（预览/建模板都会截错区域）。
                if (_currentTplId == 1)
                {
                    var arr0 = EnsureRuntime()[0];
                    if (!arr0.HasTplRoi) CaptureTplRoi(arr0);
                }
                // 预览小窗必须按「当前模板自己的快照」成套还原（图 + 它自己的轮廓）：
                // 以前这里直接拿 OutImage 配 contour_xld，保存/重开后会把模板1的图和当前模板的轮廓拼在一起
                // （现场看到「显示模板1的图片 + 模板3的轮廓线」）。
                ShowTemp(true);
                // ShowTemp 内部以 !view.IsClosed 为刷新条件，而 WPF 的 Loaded 早于 OnActivated
                // （此时 IsClosed 还是 true），这里按当前已成对的 OutImage/contour_xld 直接补刷一次小窗。
                if (view.mWindowH_Template != null && OutImage != null && OutImage.IsInitialized())
                {
                    view.mWindowH_Template.Image = new HImage(OutImage).CopyImage();
                    if (contour_xld != null && contour_xld.IsInitialized())
                        view.mWindowH_Template.WindowH.DispHobject(contour_xld, "green");
                }
            }
        }

        [NonSerialized] private CommandBase _OperateCommand;

        public CommandBase OperateCommand
        {
            get
            {
                return _OperateCommand ?? (_OperateCommand = new CommandBase(
                    (obj) =>
                    {
                        try
                        {
                            eOperateCommand par = (eOperateCommand)obj;
                            var view = ModuleView as MatchingView;
                            if (view == null)
                                return;
                            switch (par)
                            {
                                case eOperateCommand.StartLearn:
                                    IsStudying = true;
                                    if (DispImage == null || !DispImage.IsInitialized())
                                    {
                                        MessageView.Ins.MessageBoxShow("图像不能为空！");
                                        return;
                                    }

                                    TemplateFullImage = DispImage.CopyImage();
                                    // 该模板自己的整幅图：防干涉窗口按它裁剪，别让后面的学习覆盖掉
                                    CacheFullImage(_currentTplId, DispImage);


                                    view.mWindowH.HobjectToHimage(DispImage);
                                    // 学哪个模板就摆出它自己的学习框：
                                    // 有自己存的框（含模板1/老配方）就还原，没有则给一个居中默认框。
                                    // 绝不直接沿用上一个模板的框，否则会把别人的模板区域改掉。
                                    var curTpl = EnsureRuntime()[Math.Max(0, Math.Min(_currentTplId - 1,
                                        TplParamSet.MaxTemplateCount - 1))];
                                    if (curTpl != null && curTpl.HasTplRoi)
                                    {
                                        ApplyTplRoi(curTpl);
                                    }
                                    else if (
                                        _currentTplId == 1
                                        && RoiList.ContainsKey(
                                            ModuleParam.ModuleName + ROIDefine.Templet
                                        )
                                    )
                                    {
                                        ROIRectangle1 ROIRect1 = (ROIRectangle1)
                                            RoiList[ModuleParam.ModuleName + ROIDefine.Templet];
                                        view.mWindowH.WindowH.genRect1(
                                            ModuleParam.ModuleName + ROIDefine.Templet,
                                            ROIRect1.row1,
                                            ROIRect1.col1,
                                            ROIRect1.row2,
                                            ROIRect1.col2,
                                            ref RoiList
                                        );
                                    }
                                    else
                                    {
                                        view.mWindowH.WindowH.genRect1(
                                            ModuleParam.ModuleName + ROIDefine.Templet,
                                            view.mWindowH.hv_imageHeight / 2,
                                            view.mWindowH.hv_imageWidth / 2,
                                            view.mWindowH.hv_imageHeight / 2 + 150,
                                            view.mWindowH.hv_imageWidth / 2 + 150,
                                            ref RoiList
                                        );
                                    }

                                    break;
                                case eOperateCommand.Edit:
                                {
                                    // 未学习的模板没有自己的模板图/轮廓：以前会回退成模板1 的图 + 全局轮廓，
                                    // 现场看到的就是"绿色轮廓和实物偏移"，还会把模板1 的涂抹掩膜一起显示出来。
                                    var editModel = WorkModel;
                                    if (editModel == null || !editModel.IsInitialized())
                                    {
                                        MessageView.Ins.MessageBoxShow(
                                            "模板" + _currentTplId + " 还未学习，请先在图像中框选该模板并点【学习】。");
                                        return;
                                    }

                                    var tplImage = GetPreviewImage(_currentTplId);
                                    if (tplImage == null || !tplImage.IsInitialized())
                                        tplImage = OutImage;
                                    if (tplImage == null || !tplImage.IsInitialized())
                                    {
                                        MessageView.Ins.MessageBoxShow("请先学习模板！");
                                        return;
                                    }

                                    EditView editView = new EditView();
                                    editView.DataContext = EditViewModel;
                                    EditViewModel.view = editView;
                                    // 轮廓不预置：打开后由 FindModel 用当前模板自己的句柄在这张图上重算。
                                    // 传全局 contour_xld 会把上一个模板/上次执行的位置带进来，现场看到的就是错位轮廓。
                                    EditViewModel.contour_xld = null;
                                    // 用当前模板自己的模板图：拿错图编辑会让该模板的建模板参数算在别人图上
                                    EditViewModel.OutImage = tplImage;
                                    EditViewModel.matchingViewModel = this;
                                    // 每次打开都从"正常显示"起步（ViewModel 跨次复用，上次可能停在涂抹）
                                    EditViewModel.ResetEditModeForOpen();
                                    // 涂抹/干扰区按模板隔离：模板1 用老字段，模板2+ 用自己 JSON 里那份
                                    EditViewModel.PreparePaintRegion();
                                    editView.ShowDialog();
                                    break;
                                }
                                case eOperateCommand.EditOutArea:
                                    OpenInterferenceEditor();
                                    break;


                                case eOperateCommand.EndLearn:
                                    try
                                    {
                                        IsStudying = false;
                                        HideTemplateLearnBox();
                                        switch (CurModelType)
                                        {
                                            case eModelType.形状模板:
                                                WorkModel = new HShapeModel();
                                                break;
                                            case eModelType.灰度模板:
                                                WorkModel = new HNCCModel();
                                                break;
                                            default:
                                                break;
                                        }

                                        CreateModel();
                                        var learned = WorkModel;
                                        if (learned != null && learned.IsInitialized())
                                        {
                                            ExeModule();
                                            // 刚学完：用这次的学习框重新裁剪，并存成该模板自己的快照
                                            ShowTemp(false);
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        Logger.GetExceptionMsg(ex);
                                    }

                                    break;
                                case eOperateCommand.Cancel:
                                    IsStudying = false;
                                    HideTemplateLearnBox();
                                    break;

                                case eOperateCommand.AddTemplate:
                                    AddTemplate();
                                    break;
                                case eOperateCommand.CopyTemplate:
                                    CopyTemplate();
                                    break;
                                case eOperateCommand.DeleteTemplate:
                                    DeleteTemplate();
                                    break;
                                case eOperateCommand.ToggleTemplateEnabled:
                                    ToggleTemplateEnabled();
                                    break;
                                default:
                                    throw new ArgumentOutOfRangeException();
                            }
                        }
                        catch (Exception ex)
                        {
                            Logger.GetExceptionMsg(ex);
                        }
                    }
                ));
            }
        }

        [NonSerialized] private CommandBase _ExecuteCommand;

        public CommandBase ExecuteCommand
        {
            get
            {
                return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase(
                    (obj) => { ExeModule(); }
                ));
            }
        }

        [NonSerialized] private CommandBase _ConfirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase(
                    (obj) =>
                    {
                        var view = this.ModuleView as MatchingView;
                        if (view != null)
                        {
                            view.Close();
                        }
                    }
                ));
            }
        }

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "InputImageLink":
                    InputImageLinkText = obj.LinkName;
                    break;
                case "MathNumLink":
                    MathNum.Text = obj.LinkName;
                    break;
                case "InputRegionLink":
                    SearchRegionLink.Text = obj.LinkName;
                    break;
                default:
                    break;
            }
        }

        [NonSerialized] private CommandBase _LinkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand == null)
                {
                    //以GUID+类名作为筛选器
                    EventMgr.Ins
                        .GetEvent<VarChangedEvent>()
                        .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                    _LinkCommand = new CommandBase(
                        (obj) =>
                        {
                            eLinkCommand linkCommand = (eLinkCommand)obj;
                            switch (linkCommand)
                            {
                                case eLinkCommand.InputImageLink:
                                    CommonMethods.GetModuleList(
                                        ModuleParam,
                                        VarLinkViewModel.Ins.Modules,
                                        "HImage"
                                    );
                                    EventMgr.Ins
                                        .GetEvent<OpenVarLinkViewEvent>()
                                        .Publish($"{ModuleGuid},InputImageLink");
                                    break;
                                case eLinkCommand.MathNum:
                                    CommonMethods.GetModuleList(
                                        ModuleParam,
                                        VarLinkViewModel.Ins.Modules,
                                        "int"
                                    );
                                    EventMgr.Ins
                                        .GetEvent<OpenVarLinkViewEvent>()
                                        .Publish($"{ModuleGuid},MathNumLink");
                                    break;
                                case eLinkCommand.InputRegion:
                                    CommonMethods.GetModuleList(
                                        ModuleParam,
                                        VarLinkViewModel.Ins.Modules,
                                        "HRegion");
                                    EventMgr.Ins
                                        .GetEvent<OpenVarLinkViewEvent>()
                                        .Publish($"{ModuleGuid},InputRegionLink");
                                    break;
                                default:
                                    break;
                            }
                        }
                    );
                }

                return _LinkCommand;
            }
        }

        #endregion

        #region Method

        private void HControl_MouseUp(object sender, MouseEventArgs e)
        {
            try
            {
                var view = ModuleView as MatchingView;
                if (view == null)
                    return;
                ;
                ROI roi = view.mWindowH.WindowH.smallestActiveROI(
                    out string info,
                    out string index
                );
                if (index.Length < 1)
                    return;
                RoiList[index] = roi;
                // 用户拖动/重画了当前模板的学习框：立刻记到该模板名下，
                // 切到别的模板再切回来才不会用错框（模板2+ 的框也不许顶掉模板1 的）。
                if (index == TempletRoiKey)
                {
                    var arr = EnsureRuntime();
                    CaptureTplRoi(arr[Math.Max(0, Math.Min(_currentTplId - 1, arr.Length - 1))]);
                }
                ShowHText();
            }
            catch (Exception ex)
            {
            }
        }

        private void HControl_MouseWheel(object sender, MouseEventArgs e)
        {
            ShowHText();
        }

        private void HControl_MouseMove(object sender, MouseEventArgs e)
        {
            ShowHText();
        }

        public void CreateModel()
        {
            try
            {
                if (DispImage == null || !DispImage.IsInitialized())
                {
                    Logger.AddLog($"{ModuleParam.ModuleName}无图像！", eMsgType.Warn);
                    return;
                }

                ROI modelSearch = RoiList[SearchRoiKey];
                ROI modelTemplet = RoiList[ModuleParam.ModuleName + ROIDefine.Templet];
                HImage imageReduce = new HImage(DispImage.ReduceDomain(modelSearch.GetRegion()));
                if (modelTemplet == null)
                {
                    imageReduce.Dispose();
                    Logger.AddLog($"{ModuleParam.ModuleName}无模板区域！", eMsgType.Warn);
                    return;
                }

                HImage imageTemplate = new HImage(DispImage.ReduceDomain(modelTemplet.GetRegion()));

                double createStar = EditViewModel.CurStartPhi;
                double createEnd = EditViewModel.CurEndPhi;
                TplParamSet.NormalizeAngleRange(ref createStar, ref createEnd);

                var createModelParams = new CreateModelParams
                {
                    NumLevels = CurLevels,
                    StarPhi = createStar,
                    EndPhi = createEnd,
                    MinScale = Math.Round(EditViewModel.CurMinScale, 3),
                    MaxScale = Math.Round(EditViewModel.CurMaxScale, 3),
                    Polar = EditViewModel.CurCompType,
                    Optimization = EditViewModel.CurOptimization,
                    ThresholdHigh = EditViewModel.CurThreshold,
                    ThresholdLow = EditViewModel.CurMinThreshold == 0 ? 1 : EditViewModel.CurMinThreshold,
                    ScaleStep = EditViewModel.CurScaleStep,
                    AngleStep = EditViewModel.CurAngleStep,
                    MinContrast = EditViewModel.CurMinLength,
                };

                // 模型原点 = EdgesSubPix 外接框中心（形状模板的轮廓坐标就是相对它的）。
                // 主界面学习以前不记这个值（_modelRefRow 恒 0），编辑窗口一旦按"模型原始位置"兜底，
                // 轮廓就画到图像左上角 —— 现场看到的就是"绿色轮廓和实物偏移"。
                double refRow = 0, refCol = 0;
                try
                {
                    HXLDCont refEdges = imageTemplate.EdgesSubPix("canny", 1,
                        (int)createModelParams.ThresholdLow, (int)createModelParams.ThresholdHigh);
                    try
                    {
                        if (refEdges != null && refEdges.IsInitialized() && refEdges.CountObj() > 0)
                        {
                            HOperatorSet.SmallestRectangle1Xld(refEdges, out HTuple rr1, out HTuple cc1,
                                out HTuple rr2, out HTuple cc2);
                            refRow = (rr1.TupleMin().D + rr2.TupleMax().D) / 2.0;
                            refCol = (cc1.TupleMin().D + cc2.TupleMax().D) / 2.0;
                        }
                    }
                    finally { refEdges?.Dispose(); }
                }
                catch (Exception) { }

                HHandle workModel = WorkModel;
                Find.CreateModel(CurModelType,
                    imageTemplate, createModelParams, ref workModel);
                WorkModel = workModel;
                imageTemplate.Dispose(); // 模板图已用于建模，释放裁剪中间图

                if (WorkModel != null && WorkModel.IsInitialized())
                {
                    int mathNum = int.Parse(GetLinkValue(MathNum).ToString());
                    imageReduce.Dispose(); // 释放前面未使用的旧裁剪图
                    imageReduce = new HImage(DispImage.ReduceDomain(modelSearch.GetRegion()));
                    Find.FindModel(
                        CurModelType,
                        imageReduce,
                        WorkModel,
                        new FindModelParams(),
                        out Coord_Info ModeCoord
                    );
                    imageReduce.Dispose(); // 搜索图已用于验证，释放裁剪中间图

                    if (_currentTplId > 1)
                    {
                        // 句柄已由 WorkModel setter 写入当前模板槽位；这里只标记启用与类型。
                        // 角度补偿字段（ModeX/Y/Phi）不写，保持初始状态。
                        var arr = EnsureRuntime();
                        arr[_currentTplId - 1].Enabled = true;
                        arr[_currentTplId - 1].ModelType = (int)CurModelType;
                        RefreshTplItems();
                    }
                    // 学习完成后立刻把本次使用的学习框记到该模板名下
                    CaptureTplRoi(EnsureRuntime()[Math.Max(0, Math.Min(_currentTplId - 1,
                        TplParamSet.MaxTemplateCount - 1))]);
                    // 学到哪个模板就把模型原点记到哪个模板名下（模板2+ 写各自 JSON，不顶掉模板1）
                    EditViewModel.SetModelRef(refRow, refCol);
                    Logger.AddLog(ModuleParam.ModuleName + ":创建模板成功！");
                }
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
            }
        }

        /// <summary>编辑窗口确认时调用：把当前模板（含模板1）的句柄与参数正式提交。</summary>
        public void CommitTemplateAfterEdit()
        {
            // 先把本窗口的涂抹区落回"当前模板自己"那份参数（模板1 走老字段，无需写回）
            try { EditViewModel.CommitPaintRegion(); }
            catch (Exception ex)
            {
                Logger.AddLog(ModuleParam.ModuleName + "：保存模板涂抹区域失败。" + ex.Message, eMsgType.Warn);
            }
            try { CommitLearnedTemplate(); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }
        }

        public override void ShowHRoi()
        {
            var view = ModuleView as MatchingView;
            VMHWindowControl mWindowH;
            bool dispSearchRegion = true;
            if (view == null || view.IsClosed)
            {
                mWindowH = ViewDic.GetView(DispImage.DispViewID);
                dispSearchRegion = false;
            }
            else
            {
                mWindowH = view.mWindowH;
                if (mWindowH != null)
                {
                    mWindowH.ClearWindow();
                    mWindowH.Image = new HImage(DispImage);
                }
            }

            if (dispSearchRegion)
            {
                if (SearchRegionSource == eSearchRegion.矩形1)
                {
                    if (RoiList.ContainsKey(SearchRoiKey))
                    {
                        ROIRectangle1 ROIRect1 = (ROIRectangle1)
                            RoiList[SearchRoiKey];
                        mWindowH.WindowH.genRect1(
                            SearchRoiKey,
                            ROIRect1.row1,
                            ROIRect1.col1,
                            ROIRect1.row2,
                            ROIRect1.col2,
                            ref RoiList
                        );
                    }
                    else
                    {
                        mWindowH.WindowH.genRect1(
                            SearchRoiKey,
                            5,
                            5,
                            mWindowH.hv_imageHeight - 5,
                            mWindowH.hv_imageWidth - 5,
                            ref RoiList
                        );
                    }
                }
                else if (SearchRegionSource == eSearchRegion.链接区域)
                {
                    var region = GetLinkValue(SearchRegionLink);
                }
            }

            List<HRoi> roiList = mHRoi.Where(c => c.ModuleName == ModuleParam.ModuleName).ToList();
            foreach (HRoi roi in roiList)
            {
                if (roi.roiType == HRoiType.文字显示)
                {
                    HText roiText = (HText)roi;
                    ShowTool.SetFont(
                        mWindowH.hControl.HalconWindow,
                        roiText.size,
                        "false",
                        "false"
                    );
                    ShowTool.SetMsg(
                        mWindowH.hControl.HalconWindow,
                        roiText.text,
                        "image",
                        roiText.row,
                        roiText.col,
                        roiText.drawColor,
                        "false"
                    );
                }
                else if (roi.roiType == HRoiType.搜索范围)
                {
                    if (ShowSearchRegion && ModuleView == null)
                    {
                        mWindowH.WindowH.DispHobject(roi.hobject, roi.drawColor);
                    }
                }
                else
                {
                    mWindowH.WindowH.DispHobject(roi.hobject, roi.drawColor);
                }
            }

            // 算法窗口里把手动设置的 P1/P2/P3 范围框画在图像上（仅显示，不可拖拽）
            if (view != null && !view.IsClosed)
            {
                ShowRangeRects(mWindowH);
            }
        }

        /// <summary>P1/P2/P3 的固定配色（按位序取用）：没执行过也要能一眼分清哪块是哪一组</summary>
        private static readonly string[] RangeSlotColors = { "yellow", "cyan", "magenta", "orange", "green", "blue" };

        /// <summary>
        /// 在算法窗口图像上突出显示 P1/P2/P3 的坐标范围：
        /// 每个位用固定颜色、3 像素粗框、位名标注在框外上方（不遮框内结果）；
        /// 该位上次执行没有结果时整框变红并标「空→0」，
        /// 命中的那个点再套一个同色圆圈 —— 一眼看出这一位取的是哪个点。
        /// </summary>
        private void ShowRangeRects(VMHWindowControl mWindowH)
        {
            try
            {
                if (!EnableRangeGroup || OutputRanges == null || mWindowH == null) return;
                if (DispImage == null || !DispImage.IsInitialized()) return;

                double maxCol = mWindowH.hv_imageWidth - 1;
                double maxRow = mWindowH.hv_imageHeight - 1;
                if (maxCol <= 1 || maxRow <= 1) return;

                var window = mWindowH.hControl.HalconWindow;
                double shortSide = Math.Min(maxCol, maxRow);
                int slot = 0;

                foreach (var range in OutputRanges)
                {
                    if (range == null || !range.IsEnabled) continue;

                    // X = 列、Y = 行；没限定的方向铺满整幅图，越界部分裁掉
                    if (!range.TryGetDisplayRect(maxCol + 1, maxRow + 1,
                            out double row1, out double col1, out double row2, out double col2))
                    {
                        slot++;
                        continue;
                    }

                    // 没执行过时 _rangeSlotHit 为空，按"已填范围"画常规色；执行过且该位无结果才标红
                    bool hasRun = _rangeSlotHit != null && slot < _rangeSlotHit.Count;
                    bool miss = hasRun && !_rangeSlotHit[slot];
                    string color = miss ? "red" : RangeSlotColors[slot % RangeSlotColors.Length];

                    // 1) 范围框：3 像素粗框，压在结果轮廓之上也看得清
                    HOperatorSet.GenRectangle1(out HObject rect, row1, col1, row2, col2);
                    HOperatorSet.SetLineWidth(window, 3);
                    mWindowH.WindowH.DispHobject(rect, color);
                    HOperatorSet.SetLineWidth(window, 1);
                    rect.Dispose();

                    // 2) 位名写在框外上方，避免盖住框里的点；顶到图像上沿时退回框内左上角
                    string label = miss ? "[" + range.Name + " 空→0]" : "[" + range.Name + "]";
                    int fontSize = (int)Math.Round(Math.Max(20, Math.Min(shortSide * 0.024, 64)));
                    double labelRow = row1 - fontSize * 1.25;
                    if (labelRow < fontSize * 0.4) labelRow = row1 + fontSize * 0.15;
                    // HText 构造函数里 (row, col) 两个参数实际当 (列, 行) 用，见 HRoi.cs 类注释
                    mWindowH.WindowH.DispText(new HText(color, label, col1, labelRow, fontSize));

                    // 3) 命中点套同色圆圈：这一位到底取了哪个点，直接看出来
                    if (!miss && _rangeSlotMap != null && _matchCoords != null && slot < _rangeSlotMap.Count)
                    {
                        int itemIndex = _rangeSlotMap[slot];
                        if (itemIndex >= 0 && itemIndex < _matchCoords.Count)
                        {
                            var hit = _matchCoords[itemIndex];
                            double radius = Math.Max(14, Math.Min(shortSide * 0.016, 70));
                            HOperatorSet.GenCircle(out HObject circle, hit.Y, hit.X, radius);
                            HOperatorSet.SetLineWidth(window, 3);
                            mWindowH.WindowH.DispHobject(circle, color);
                            HOperatorSet.SetLineWidth(window, 1);
                            circle.Dispose();
                        }
                    }

                    slot++;
                }
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
            }
        }

        /// <summary>
        /// 监听 P1/P2/P3 的范围参数：用户一改数值，图像上的框跟着动。
        /// </summary>
        private void AttachRangeWatchers()
        {
            var ranges = OutputRanges;
            ranges.CollectionChanged -= OnOutputRangesCollectionChanged;
            ranges.CollectionChanged += OnOutputRangesCollectionChanged;

            foreach (var range in ranges)
            {
                range.PropertyChanged -= OnOutputRangePropertyChanged;
                range.PropertyChanged += OnOutputRangePropertyChanged;
            }
        }

        private void OnOutputRangesCollectionChanged(object sender,
            System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            AttachRangeWatchers();
            ResetRangeResult();
            RequestRangeRedraw();
        }

        private void OnOutputRangePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(OutputRangeModel.Name)) return;
            ResetRangeResult();
            RequestRangeRedraw();
        }

        /// <summary>
        /// 范围参数一改，上次执行留下的"命中/空"结论就作废，
        /// 否则框的颜色和"无结果"标注会跟新范围对不上。
        /// </summary>
        private void ResetRangeResult()
        {
            _rangeSlotMap = null;
            _rangeSlotHit = null;
        }

        /// <summary>
        /// 请求重画算法窗口（延迟 150ms 合并连续输入，避免 NumericUpDown 每敲一下都整窗重绘）。
        /// </summary>
        private void RequestRangeRedraw()
        {
            try
            {
                var view = ModuleView as MatchingView;
                if (view == null || view.IsClosed) return;
                if (DispImage == null || !DispImage.IsInitialized()) return;

                if (_rangeRedrawTimer == null)
                {
                    _rangeRedrawTimer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(150)
                    };
                    _rangeRedrawTimer.Tick += (s, e) =>
                    {
                        _rangeRedrawTimer.Stop();
                        try
                        {
                            ShowHRoi();
                        }
                        catch (Exception ex)
                        {
                            Logger.GetExceptionMsg(ex);
                        }
                    };
                }

                _rangeRedrawTimer.Stop();
                _rangeRedrawTimer.Start();
            }
            catch
            {
                // 重画只是可视化提示，失败不影响算法
            }
        }

        private void ShowHText()
        {
            var view = ModuleView as MatchingView;
            if (view == null)
                return;
            if (DispImage == null)
                return;
            ShowTool.SetFont(view.mWindowH.hControl.HalconWindow, 15, "false", "false");
            if (SearchRegionSource == eSearchRegion.矩形1 && RoiList.Count > 0)
            {
                HTuple info = RoiList[SearchRoiKey].GetModelData();
                Rectangle1SearchRegion.Row1 = Math.Round(info.DArr[0], 0);
                Rectangle1SearchRegion.Col1 = Math.Round(info.DArr[1], 0);
                Rectangle1SearchRegion.Row2 = Math.Round(info.DArr[2], 0);
                Rectangle1SearchRegion.Col2 = Math.Round(info.DArr[3], 0);
                if (
                    info.DArr[2] > view.mWindowH.hv_imageHeight
                    || info.DArr[3] > view.mWindowH.hv_imageWidth
                )
                {
                    ROIRectangle1 roiRect1 = new ROIRectangle1(
                        Rectangle1SearchRegion.Row1,
                        Rectangle1SearchRegion.Col1,
                        view.mWindowH.hv_imageHeight - 5,
                        view.mWindowH.hv_imageWidth - 5
                    );
                    RoiList[SearchRoiKey] = roiRect1;
                }

                if (!IsStudying)
                {
                    ShowTool.SetMsg(
                        view.mWindowH.hControl.HalconWindow,
                        "搜索框",
                        "image",
                        info.DArr[1] + 5,
                        info.DArr[0] + 5,
                        "cyan",
                        "false"
                    );
                }
            }

            if (SearchRegionSource == eSearchRegion.链接区域)
            {
                var region = GetLinkValue(searchRegionLink);
                if (region is HRegion hRegion)
                {
                    // 获取region 最左上角的点
                    hRegion.SmallestRectangle1(out HTuple row, out HTuple col, out HTuple row1, out HTuple col1);
                    ShowTool.SetMsg(
                        view.mWindowH.hControl.HalconWindow,
                        "搜索框",
                        "image",
                        col1 + 5,
                        row1 + 5,
                        "cyan",
                        "false"
                    );
                    ShowHRoi(new HRoi(ModuleParam.ModuleEncode, ModuleParam.ModuleName, "", HRoiType.检测范围, "blue",
                        hRegion, false, false));
                }
            }

            if (IsStudying & RoiList.ContainsKey(ModuleParam.ModuleName + ROIDefine.Templet))
            {
                HTuple info1 = RoiList[ModuleParam.ModuleName + ROIDefine.Templet].GetModelData();
                ShowTool.SetMsg(
                    view.mWindowH.hControl.HalconWindow,
                    "学习框",
                    "image",
                    info1.DArr[1],
                    info1.DArr[0],
                    "cyan",
                    "false"
                );
            }
        }

        /// <summary>
        /// 刷新"模版设置"小窗的模板预览。
        /// preferCache=true（切换模板）：优先用该模板自己的快照还原，绝不用别的模板的框去裁剪；
        /// preferCache=false（刚学完）：用当前学习框重新裁剪，并把结果存成该模板的快照。
        /// 目标模板还没学过、也没有快照时保持原画面，绝不把小窗刷成空白。
        /// </summary>
        private void ShowTemp(bool preferCache = true)
        {
            int tplId = Math.Max(1, Math.Min(_currentTplId, TplParamSet.MaxTemplateCount));
            try
            {
                SeedTemplateOnePreviewIfNeeded();
                if (preferCache && TryShowCachedPreview(tplId)) return;

                if (WorkModel == null || !WorkModel.IsInitialized())
                {
                    // 没学过的模板：有快照就显示快照，没有就保持原画面（清空会像"图像消失了"）
                    if (TryShowCachedPreview(tplId)) return;
                    Logger.AddLog(ModuleParam.ModuleName + "：模板" + tplId + " 尚未学习，预览保持不变。");
                    return;
                }

                // 裁剪源：当前采集图优先；没采图（离线打开配方/未运行流程）时优先用该模板自己学习时的
                // 整幅图快照，最后才退回老字段 TemplateFullImage（那是模板1 学习时的那帧整图）。
                HObject source;
                if (DispImage != null && DispImage.IsInitialized())
                {
                    source = (HObject)DispImage;
                }
                else if (_tplFullImages != null && _tplFullImages.TryGetValue(tplId, out var ownFull)
                         && ownFull != null && ownFull.IsInitialized())
                {
                    source = ownFull;
                }
                else
                {
                    source = TemplateFullImage;
                }
                if (source == null || !source.IsInitialized())
                    return;
                if (RoiList == null || !RoiList.ContainsKey(TempletRoiKey))
                    return;

                //模板区域（当前模板自己的学习框，切模板时已由 ApplyTplRoi 还原）
                HRegion ModeRegion = RoiList[TempletRoiKey].GetRegion();
                //在模板窗口显示模板
                HOperatorSet.ReduceDomain(source, ModeRegion, out HObject CutImage);
                HOperatorSet.CropDomain(CutImage, out HObject croppedTemp);
                // 模板图必须自己持有一份像素：Halcon 的裁剪结果与采集缓冲区可能共享内存，
                // 相机下一帧覆盖缓冲区后，这块模板图会变成后来拍的照片。
                using (HImage tmp = new HImage(croppedTemp))
                {
                    OutImage = tmp.CopyImage();
                }
                //求中心
                HOperatorSet.AreaCenter(
                    ModeRegion,
                    out HTuple FormArea,
                    out HTuple FormY,
                    out HTuple FormX
                );
                HOperatorSet.AreaCenter(
                    OutImage,
                    out HTuple ToArea,
                    out HTuple ToY,
                    out HTuple ToX
                );
                //检测结果-对XLD应用任意加法 2D 变换
                HOperatorSet.VectorAngleToRigid(
                    0,
                    0,
                    0,
                    ToY - (FormY - MathCoord.Y),
                    ToX - (FormX - MathCoord.X),
                    0,
                    out HTuple tempMat2D
                );
                if (CurModelType == eModelType.形状模板 && WorkModel is HShapeModel shapeModel)
                    contour_xld = shapeModel.GetShapeModelContours(1)
                        .AffineTransContourXld(new HHomMat2D(tempMat2D));
                else
                    contour_xld = null;

                // 存成该模板自己的快照：之后再切走/切回都用它，谁也不会覆盖谁
                CachePreview(tplId, OutImage, contour_xld);

                var view = ModuleView as MatchingView;
                if (view == null || view.mWindowH_Template == null)
                    return;
                //显示
                view.mWindowH_Template.Image = new HImage(OutImage).CopyImage();
                if (contour_xld != null && contour_xld.IsInitialized())
                    view.mWindowH_Template.WindowH.DispHobject(contour_xld, "green");
            }
            catch (Exception ex)
            {
                Logger.AddLog(ModuleParam.ModuleName + ":" + ex.Message);
            }
        }

        /// <summary>
        /// 打开"编辑干涉区域"：每个模板各编各的区域，互不共用。
        /// 模板1 的区域本体仍存在 EditOutSideViewModel.FinalRegion 上（老配方/旧版本软件通道）；
        /// 模板2/3/4 编辑时临时借用同一套控件，关闭后必须把控件里的值还原成模板1 的那份。
        /// </summary>
        private void OpenInterferenceEditor()
        {
            if (OutImage == null || !OutImage.IsInitialized())
            {
                MessageView.Ins.MessageBoxShow("请先学习模板！");
                return;
            }

            if (TemplateFullImage == null || !TemplateFullImage.IsInitialized())
            {
                MessageView.Ins.MessageBoxShow("模板全图不存在，请重新学习一次模板！");
                return;
            }

            var view = ModuleView as MatchingView;
            if (view == null) return;

            int tplId = Math.Max(1, Math.Min(_currentTplId, TplParamSet.MaxTemplateCount));
            var tpl = EnsureRuntime()[tplId - 1];
            // 只允许给"已经学过"的模板设干涉区域：没学过就没有自己的学习框与参考位姿，
            // 算出来的区域坐标会落到别的模板身上（这也是以前模板互相污染的一个入口）。
            var curModel = WorkModel;
            if (curModel == null || !curModel.IsInitialized())
            {
                MessageView.Ins.MessageBoxShow("当前模板还没学习，请先点【学习】创建模板！");
                return;
            }
            // 优先用该模板自己学习时的整幅图（模板2 学习会把共享的 TemplateFullImage 换掉）
            HObject fullImage = GetFullImage(tplId) ?? TemplateFullImage;
            // 先摆出该模板自己的学习框：下面的裁剪范围按它算，摆错框就会截到别的模板的图
            ApplyTplRoi(tpl);

            var vm = EditOutSideViewModel;
            int savedLower = vm.LowerValue;
            int savedUpper = vm.UpperValue;
            int savedAllow = vm.AllowArea;
            bool savedReverse = vm.ReverseGray;
            HObject savedEditing = vm.EditingRegion;
            bool savedConfirmed = vm.Confirmed;
            // 防干涉窗口的参考位姿 MathCoord 是控件级共享字段（老配方里就是模板1 的锚点）：
            // 编辑模板2+ 时 FindModel 会把它改成模板2 的坐标，关闭时必须还原，
            // 否则模板1 的干涉区域会按"最后编辑那个模板的锚点"去摆放，表现为最后编辑的
            // 区域在所有模板轮廓上生效/错位。
            Coord_Info savedMath = vm.MathCoord;
            int savedEditingTplId = vm.EditingTemplateId;

            try
            {
                // 上一次弹窗留下的轮廓不能带进来（FindModel 没找到时会保留旧值 → 看到别的模板的轮廓）
                vm.contour_xld = null;

                if (tplId > 1)
                {
                    // 模板2+：把该模板已存的区域/阈值临时填进同一套控件
                    HObject own = (tpl != null && tpl.HasOutRegion)
                        ? TplParamSet.DecodeRegion(tpl.OutRegionRows, tpl.OutRegionColBegins,
                            tpl.OutRegionColEnds)
                        : null;
                    // 即使没设置过也要给一个"未初始化但不是 null"的占位，
                    // 这样涂抹只会写进这份临时区域，绝不会落到模板1 的 FinalRegion 上
                    vm.EditingRegion = own ?? new HObject();
                    // 用已初始化的空区域占位（CountObj=0），避免后续显示/清空逻辑踩未初始化句柄；
                    // EditingRegion 本身 [NonSerialized]，不会进配方。
                    if (vm.EditingRegion != null && !vm.EditingRegion.IsInitialized())
                        vm.EditingRegion.GenEmptyObj();
                    if (tpl != null && tpl.HasOutRegion)
                    {
                        vm.LowerValue = tpl.OutLowerValue;
                        vm.UpperValue = tpl.OutUpperValue;
                        vm.AllowArea = tpl.OutAllowArea;
                        vm.ReverseGray = tpl.OutReverseGray;
                        // 锚点先用该模板自己的存档：万一 FindModel 没找到，也不会沿用模板1 的位姿
                        vm.MathCoord = new Coord_Info(tpl.OutMathY, tpl.OutMathX, tpl.OutMathPhi, 0);
                    }
                    else
                    {
                        vm.MathCoord = new Coord_Info();
                    }
                }
                else
                {
                    vm.EditingRegion = null;   // 模板1 直接编辑 FinalRegion（锚点继续用 vm.MathCoord 自己那份）
                }

                vm.EditingTemplateId = tplId;
                vm.Confirmed = false;
                // 每次打开都从"正常显示"起步：上次可能停在涂抹模式，单选框会骗现场
                vm.ResetEditModeForOpen();
                string tplName = tpl != null && !string.IsNullOrEmpty(tpl.Name) ? tpl.Name : "模板" + tplId;
                vm.TitleText = "编辑干涉区域 - " + tplName;

                var editOutSideView = new EditOutSideView();
                editOutSideView.DataContext = vm;

                var ModeRoi = RoiList[TempletRoiKey] as ROIRectangle1;
                if (ModeRoi == null)
                {
                    MessageView.Ins.MessageBoxShow("模板区域无效，请重新学习模板！");
                    return;
                }
                var len1 = (ModeRoi.col2 - ModeRoi.col1) / 2;
                var len2 = (ModeRoi.row2 - ModeRoi.row1) / 2;
                // 截取选取图像
                HOperatorSet.GenRectangle2(out HObject rectangle, ModeRoi.midR, ModeRoi.midC, 0,
                    len1 * 3, len2 * 3);
                //在模板窗口显示模板
                HOperatorSet.ReduceDomain(fullImage, rectangle, out HObject CutImage);
                HOperatorSet.CropDomain(CutImage, out HObject cutTemp);
                // 同样必须复制像素，避免防干涉窗口的模板图与模板全图/采集缓冲区共享内存
                using (HImage tmp = new HImage(cutTemp))
                {
                    CutImageDisable = tmp.CopyImage();
                }
                vm.OutImage = CutImageDisable;
                vm.matchingViewModel = this;
                vm.view = editOutSideView;
                editOutSideView.ShowDialog();

                if (vm.Confirmed)
                    CommitInterference(tplId, tpl);
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
            }
            finally
            {
                // 无论确认还是取消，都把控件里的值还原成模板1 的那份
                HObject temp = vm.EditingRegion;
                vm.EditingRegion = savedEditing;
                if (temp != null && !ReferenceEquals(temp, savedEditing))
                {
                    try { temp.Dispose(); } catch { }
                }
                vm.LowerValue = savedLower;
                vm.UpperValue = savedUpper;
                vm.AllowArea = savedAllow;
                vm.ReverseGray = savedReverse;
                vm.Confirmed = savedConfirmed;
                vm.EditingTemplateId = savedEditingTplId;
                // 模板2+ 的编辑不得改动模板1 的锚点；模板1 自己编辑时保留本次 FindModel 重算的锚点（老行为）
                if (tplId > 1)
                {
                    vm.MathCoord = savedMath;
                    vm.contour_xld = null;
                }
            }
        }

        /// <summary>把弹窗里涂好的干涉区域写回指定模板（模板1 同时保留在 EditOutSideViewModel 上）。</summary>
        private void CommitInterference(int tplId, TplParamSet tpl)
        {
            if (tpl == null) return;
            var vm = EditOutSideViewModel;
            // 取区域必须按 tplId 走各自的通道：模板1 只认 FinalRegion；模板2+ 只认本次编辑的
            // EditingRegion，绝不能在 EditingRegion 为 null 时回退到 FinalRegion（那会把
            // 最后编辑的模板2 区域写进模板1，或反过来让模板2 抄到模板1 的区域）。
            HObject region = tplId <= 1 ? vm.FinalRegion : vm.EditingRegion;
            bool has = HasRegionContent(region);

            tpl.HasOutRegion = false;
            tpl.OutRegionRows = new int[0];
            tpl.OutRegionColBegins = new int[0];
            tpl.OutRegionColEnds = new int[0];
            if (has && TplParamSet.TryEncodeRegion(region,
                    out int[] rows, out int[] colBegins, out int[] colEnds))
            {
                tpl.HasOutRegion = true;
                tpl.OutRegionRows = rows;
                tpl.OutRegionColBegins = colBegins;
                tpl.OutRegionColEnds = colEnds;
            }

            tpl.OutLowerValue = vm.LowerValue;
            tpl.OutUpperValue = vm.UpperValue;
            tpl.OutAllowArea = vm.AllowArea;
            tpl.OutReverseGray = vm.ReverseGray;
            tpl.OutMathX = vm.MathCoord.X;
            tpl.OutMathY = vm.MathCoord.Y;
            tpl.OutMathPhi = vm.MathCoord.Phi;

            InvalidateOutRegionCache(tplId);
            Logger.AddLog(ModuleParam.ModuleName + "：模板" + tplId + " 的干涉区域已保存（"
                + (tpl.HasOutRegion ? "有区域" : "已清空") + "）。");
        }

        // 判定匹配到工件边上是否有干涉（按命中模板各自的干涉区域判断，不共用）
        private bool CheckInterference(Coord_Info mathCoord, int tplId, TplParamSet tpl)
        {
            try
            {
                var setting = GetOutSideSetting(tplId, tpl);
                if (!setting.Has) return true;   // 该模板没设干涉区域 = 不判干涉

                HOperatorSet.VectorAngleToRigid(setting.Y, setting.X,
                    setting.Phi, mathCoord.Y, mathCoord.X, mathCoord.Phi,
                    out HTuple TemphomMat2D);

                var finalRegionAffined = new HHomMat2D(TemphomMat2D).AffineTransRegion(
                    new HRegion(setting.Region),
                    "nearest_neighbor");

                HImage imageReduce1 = new HImage(DispImage).ReduceDomain(finalRegionAffined);
                finalRegionAffined.Dispose();
                HRegion hRegion;
                if (setting.Reverse)
                {
                    var regionlow = imageReduce1.Threshold((double)0, setting.Lower);
                    var regionup = imageReduce1.Threshold(setting.Upper, (double)255);
                    hRegion = regionlow.Union2(regionup);
                    regionlow.Dispose();
                    regionup.Dispose();
                }
                else
                {
                    hRegion = new HRegion(imageReduce1.Threshold((double)setting.Lower,
                        setting.Upper));
                }
                imageReduce1.Dispose();

                var area = hRegion.Area;

                var result = area.D <= setting.Allow;

                ShowHRoi(new HRoi(
                    ModuleParam.ModuleEncode,
                    ModuleParam.ModuleName,
                    ModuleParam.Remarks,
                    HRoiType.检测范围,
                    "red",
                    new HObject(hRegion),
                    true,
                    true
                ));
                hRegion.Dispose();
                return result;
            }
            catch (Exception ex)
            {
                Logger.AddLog(ModuleParam.ModuleName + ":" + ex.Message);
                return false;
            }
        }


        private (double x, double y) TranMathPointToMark(Coord_Info mathCoord)
        {
            if (EditViewModel.Points.Count >= 2)
            {
                var deltaX = EditViewModel.Points[1].PointX - EditViewModel.Points[0].PointX;
                var deltaY = EditViewModel.Points[1].PointY - EditViewModel.Points[0].PointY;
                HOperatorSet.VectorAngleToRigid(
                    0,
                    0,
                    0,
                    mathCoord.Y,
                    mathCoord.X,
                    mathCoord.Phi,
                    out var tempMat2D
                );
                Aff.Affine2d(tempMat2D, deltaX, deltaY
                    ,
                    out var matchX, out var matchY);
                return (matchX, matchY);
            }
            else
            {
                return (0, 0);
            }
        }

        #endregion
    }
}