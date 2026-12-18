# Plugin.YoloCls 目标检测改造说明

> 结论先说：**原版名义上有检测分支，但实际跑不出可用结果。** 现已修复并验证可用。

---

## 一、诊断：原版为什么用不了检测

底层推理库 `Yolo_OpenVINO` 本身是完整的（detect / obb / segment / classify 都实现了），
`YoloClsViewModel.ExeModule()` 里也确实有一个 `else` 分支在往结果里写 `LabelName1..N / X1..N`。
所以「有没有检测输出」这个问题的答案是：**代码写了，但那条路是死的**。

逐条列问题（全部已修）：

| # | 问题 | 后果 |
|---|---|---|
| 1 | `InferenceDetect` 内部 `catch { return null; }` | 任何异常都只剩一句「检测失败」，现场无法定位 |
| 2 | 输出变量只增不减（`AddOutputParam` 是「有则覆盖、无则新增」） | 上次 5 个框、这次 2 个框，下游读 `X3` 拿到的是**上一张图**的数据 |
| 3 | 检测分支从不调用 `ShowHRoi` | 流程运行时画面上一个框都不显示（只有模块窗口里的 Image 控件能看到） |
| 4 | 只有 `X1..XN` 逐项输出，没有总数、没有数组 | 下游无法遍历，也无法判断「到底检出了几个」 |
| 5 | `X/Y` 是**框中心**却按左上角的语义命名，且不做图像范围裁剪 | 坐标可能为负或越界，关联 ROI/测量时取错位置 |
| 6 | `Image` 位图每次推理新建、旧的从不 `Dispose` | 7×24 运行内存稳定上涨 |
| 7 | 输出只认 `[1, 4+nc, N]` 一种格式 | 用 `nms=True` / end2end 导出的模型（`[1,300,6]`）会被当成 296 个「类别」解析，出来是垃圾框 |
| 8 | 模型路径含中文时 OpenVINO 直接报 `Could not open the file` 且乱码 | 中文目录下根本加载不了模型 |
| 9 | `isLoaded` 只有一个开关，换模型不重置 | 换模型后仍用旧模型推理 |
| 10 | `Release|AnyCPU` 缺 `AllowUnsafeBlocks`（`YoloOnnx.csproj`） | 整个解决方案 **Release 编译直接失败**（CS0227） |

---

## 二、改了什么

### 1. `03ThirdPartyDll/YoloOnnx/Yolo-OpenVINO.cs`

- 新增 `LastError` / `LastException`：失败原因能传到界面，不再是「检测失败」四个字
- 新增 `IsModelLoaded` / `TaskType` / `InputShape` / `LastOutputShape` / `LastMaxScore`
- `InferenceDetect` 重写：
  - 支持 **两种导出格式**：`[1,4+nc,N]`（原始）与 `[1,N,6]`（内置 NMS）
  - 分数取**所有类别中的最大值**，不再只遍历「第 j 个类别固定锚点」
  - 反 letterbox 还原到原图坐标，并**裁剪到图像范围**
  - `[1,N,6]` 的坐标空间自动判别（letterbox 空间 / 原图空间都能吃）
- `LoadOnnxModel`：元数据缺失时给明确中文提示，不再抛 `NullReferenceException`
- `ParseLabelNames`：JSON 与 Python 字面量（`{0: '螺丝'}`）两种 names 写法都支持
- 所有 `catch` 都记录原因

### 2. `02Plugins/015深度学习/Plugin.YoloCls/ViewModels/YoloClsViewModel.cs`

- 显示名 `YOLO CLS` → **`YOLO 检测`**，图标改为 `YOLO-DETECT`（类名保持不变，老工程可正常反序列化）
- **每次执行先清空本模块输出**，彻底消除残留数据
- 检测输出改为「三层」：

  | 变量 | 类型 | 说明 |
  |---|---|---|
  | `数量` | int | 本次检测到的目标个数 |
  | `LabelName` / `LabelId` | string[] / int[] | 类别名 / 类别号 |
  | `Confidence` | double[] | 置信度 |
  | `X` / `Y` | double[] | **左上角**坐标 |
  | `Width` / `Height` | double[] | 宽高 |
  | `CX` / `CY` | double[] | 中心坐标 |
  | `Angle` | double[] | 角度（度） |
  | `LabelName1..N` / `X1..N` … | 单值 | 兼容老用法，顺序跟数组一致 |

- 新增 **`输出排序`**（`YoloOnnx.BoxSorter`）：置信度序 / 行优先(左→右、右→左、蛇形) /
  列优先 / X升序 / Y升序，默认 **行优先(左→右)**。明细见第三章第 4 节。
- 结果图按排好序的框绘制并标 `#序号`（仅非置信度序时），序号与 `X[i]` 对齐。

  数组可直接用框架语法 `模块名.X[0]`、循环里 `模块名.X[i]` 遍历。

- **画框**：`Halcon` 矩形 + 类别/置信度文字，支持颜色、是否显示、最多框数
- **中文模型路径自动转存**：检测到非 ASCII 路径时复制到 `%TEMP%\YoloClsModelCache`（按文件大小+时间戳哈希缓存），
  OpenVINO 得以正常加载。首次复制大模型会有一次几百 MB 的 IO，之后走缓存。
- 换模型自动重新加载；`MaxBoxes` / `ShowBox` / `ShowLabel` / `DrawColor` 四个新参数
- 位图释放修正（`DrawReg` 会 Dispose 原图，不能再拿它兜底）
- `AddOutputParams()` 补 `base.AddOutputParams()`

### 3. `Views/YoloClsView.xaml` + `YoloClsView.xaml.cs`

**界面问题修复（现场反馈：滑杆没数值、图放大不了）**

| 原来 | 现在 |
|---|---|
| 置信度/IOU 只有一根滑杆，拖到多少看不见 | 滑杆右侧加数值框，实时显示 `0.50`，也可直接输入 |
| 图像区域上下各占一半：上面 Halcon 窗口只显示原图（没框），下面 WPF `Image` 有框但**不能缩放** | 整块区域改成可缩放的结果图查看器：滚轮缩放、左键拖动平移、`适应`／`1:1`／`＋`／`－` 按钮、右上角显示缩放百分比 |
| 右侧参数越加越多，底部按钮被挤掉 | 参数区套 `ScrollViewer`，内容多了可滚动 |

缩放细节：
- 以鼠标位置为锚点缩放，不会每次跳走
- 放大到 ≥100% 自动切 `NearestNeighbor`（保留真实像素边缘，查缺陷不会糊），缩小时用高质量插值
- 只在**图像像素尺寸变化**时自动适应窗口；同一尺寸反复检测不会重置你手动放大的位置

**其他**
- 「在画面上画检测框」→「**在结果图上**画检测框」，且现在真正控制结果图（之前只控制已隐藏的 Halcon 层）
- 模块窗口打开时不再往隐藏的 Halcon 层画 400 多个框（纯浪费），只在流程运行/主画面显示时画
- `绘图耗时` 之前永远是 0（从来没赋值），现在实测
- 分组标题「路径不包含中文」→「中文路径会自动转存」，不再误导

### 4. `YoloOnnx.csproj`

`Release|AnyCPU` 补 `AllowUnsafeBlocks`（原本只有 Debug 有，导致 Release 编译失败）。

---

### 5. 检测框不显示在主画面 —— 2026-11-02 追加

**现象**：流程运行完，`视窗图像` 里只有原图，一个框都没有；变量里 `数量 = 12` 是正常的。

**根因（框架层）**：关掉模块窗口后 `ModuleView` 不会被置 `null`，
`ModuleViewBase.OnClosing` 里 `IsClosed = true` 这行**被注释掉了**，
唯一被清掉的只有 `ModuleView.mWindowH`（Dispose 后置 null）。

于是基类 `ShowHRoi()` 的判断 `ModuleView == null || IsClosed` 恒为假，
它转去 `ModuleView.mWindowH` 上画 —— 那是个 `null`，`?.` 一路静默跳过，**什么也没画**。

**影响面**：只要打开过一次模块窗口再关掉，这个模块的 ROI 就再也不会显示在主页面上。
（各插件普遍存在这个问题，只是没人往这个方向查。）

**修法**（`YoloClsViewModel`）：

- 判据补上 `ModuleView.mWindowH != null`——这是「窗口是否真的可用」唯一可靠的信号
- 不再调用基类 `ShowHRoi()`，改为自己解析窗口后逐个 `DispHobject`：

  ```csharp
  if (ModuleView != null && !ModuleView.IsClosed && ModuleView.mWindowH != null)
      return ModuleView.mWindowH;                 // 模块窗口开着，就画它
  return ViewDic.GetView(DispImage.DispViewID);   // 否则画图像所属视图
  ```

  注意 `ViewDic.GetView(id)` 内部是 `GetCanvas(id + 1)`，`id` 必须原样传 `DispViewID`，
  不能自作主张改值。

- 解析不到窗口时写一条 `Warn` 日志（只写一次，避免刷屏），现场可据此自查

---

### 7. 换主机后加载模型闪退 —— 2026-11-02 追加

**现象**：软件和模型复制到另一台主机（全英文路径），点「加载模型」进程直接退出，无报错无日志。

**为什么 try/catch 拦不住**：闪退是**原生层（C++）直接杀掉进程**，
托管异常根本没机会抛。随包的是 `openvino.dll 2025.0`，这类崩溃只有两种常见来源：

| 来源 | 说明 |
|---|---|
| **CPU 不支持 AVX2** | OpenVINO 2024 起 CPU 插件强制要求 AVX2。老工控机（4 代酷睿以前 / 赛扬 / 老 Atom）会在 `compile_model` 执行非法指令，进程当场死 |
| **AUTO 设备枚举** | 原来用 `"AUTO"`，会枚举 GPU/NPU 插件。目标机显卡驱动不匹配时，光枚举就可能崩 |

**改法**（`Yolo-OpenVINO`）：

1. 进入原生层**之前**先查 AVX2（`IsProcessorFeaturePresent(40)`），
   不支持就抛 `PlatformNotSupportedException`，弹**明确中文提示**，不再闪退：
   > 这台电脑的 CPU 不支持 AVX2 …CPU 型号：xxx …处理办法：换主机或改用 ONNXRuntime
2. 设备名从 `"AUTO"` 改为 **`"CPU"`**（`PreferredDevice` 可改），避免 GPU 驱动问题
3. 每个原生调用前写一行诊断日志到 `%TEMP%\YoloOnnx_trace.log`（每条都 Flush，
   防的就是「写下一行时进程没了」）
4. 模块界面「模型信息」下方新增**本机环境**一行：`OS / 64位进程 / CPU / AVX2`
5. 加载失败的弹窗里附带本机环境与日志路径

**0x8007007E 的处理（2026-11-02 现场实测）**：

`DllNotFoundException: Unable to load DLL 'openvino_c': 找不到指定的模块 (0x8007007E)`
= **openvino_c.dll 的下层依赖没找到**，跟模型、路径、中文都无关。

逐层解析导入表的结果（`00Exe` 里一个 VC 运行库都没有）：

| openvino_c.dll 的依赖 | 来源 |
|---|---|
| `MSVCP140.dll` / `VCRUNTIME140.dll` / `VCRUNTIME140_1.dll` | **VC++ 2015-2022 x64 运行库**，需目标机自行安装 |
| `KERNEL32.dll`、`api-ms-win-crt-*` | 系统自带 |

`vcruntime140_1.dll` 是 VS2019 16.5 之后才有的，只装过 VC++ 2015 的机器上一定没有
—— 表现就是「其他功能都正常，只有 OpenVINO 报错」。

现在加载前会用 `LoadLibrary` 逐个探测，把**具体缺哪个文件名**直接报出来，
并给出「装 vc_redist.x64.exe」或「拷 VC运行库x64 里的 DLL 到 00Exe」两条路。

随包已附 `NEW\VC运行库x64\`（6 个 x64 DLL + 说明），无网环境可直接拷。

**换机器诊断三板斧**：

1. 看模块界面「本机环境」里的 `AVX2=True/False`
2. 复现后打开 `%TEMP%\YoloOnnx_trace.log`，看最后一行停在哪一步
   （`1/5 创建 Core` → `2/5 read_model` → `3/5 compile_model` → `4/5 create_infer_request` → `5/5 元数据`）
3. 确认 `openvino.dll` / `openvino_intel_cpu_plugin.dll` / `tbb12.dll` 与主程序 **exe 同目录**

---

### 6. OBB（旋转框）支持 —— 2026-10-30 追加

**原状**：`InferenceObb` 有实现，但结果根本不能用。三个致命点：

| 问题 | 后果 |
|---|---|
| 按「类别 × anchor」双层循环各自建框，没取 argmax | 同一个位置产出 nc 个不同类别的重复框 |
| NMS 用轴对齐 IoU，忽略 `Angle` | 斜放但外接矩形相交的框被误压，真目标丢失 |
| `labelNames[j]` 直接索引 | 缺类别名时抛 `KeyNotFoundException`，被外层 catch 吞成「检测失败」 |

**已改**（`Yolo-OpenVINO.cs`）：
- 每个 anchor 先 argmax 再建框；theta 从 `shape[1]-1` 单独取，类别数 `nc = shape[1]-5`
- 新增**多边形 IoU + class-aware 旋转 NMS**（Sutherland–Hodgman 裁剪，旋转矩形是凸的，结果精确）
  - 坑：裁剪的「内侧判定」必须跟随多边形绕向，写死 `cross>=0` 会让交集恒为空，
    表现为「旋转框永不互相抑制」——不报错、只是框变多，极难发现
- `Boxes.Corners`（8 个角点）+ `AngleDegrees`，绘制与下游都不必再自己换算角度
- 坐标裁剪 + 角度归一化到 `[-π, π)`
- 异常改为记录到 `LastError`，不再静默

**已改**（`YoloClsViewModel.cs`）：
- `DrawBoxRoi`：有角点时用 `GenContourPolygonXld` 画**四边形**，没有才退回 `GenRectangle1`
- `X/Y` 对 OBB 改为**外接框左上角**（角点 min/max），不再是「中心减半个宽」
- 新增输出 `P1X..P4Y`（四个角点数组），下游纠偏/抓取直接用；
  detect 模型下按轴对齐框给四个角，变量始终存在，换模型不会断链
- 标签文字对 OBB 追加角度：`齿轮 88.0% 5.8°`

**已修**（`InferenceResult.DrawRects`）：
- 标签原来是「绿底 + 绿字」，字完全看不见 → 改半透明黑底 + 彩色字
- 字号按 `图像尺寸/模型输入尺寸` 算出来会撑成 30px 大块 → 夹在 11~24px

**验证**（真实 OBB 模型 + 真实图片）：
```
输出形状 [1, 8, 2100]   2 个检测框
齿轮 conf=0.09 X=186.2 Y=63.0 W=91.6 H=77.8 θ=5.8°   角点面积 7125.5 = W×H ✓
齿轮 conf=0.06 X=554.4 Y=364.4 W=119.9 H=104.4 θ=4.0° 角点面积 12516.5 = W×H ✓
```
另用合成 OBB 模型做了数值断言：角度 0.5rad 解析、角点与 ultralytics
`xywhr2xyxyxyxy` 公式逐点一致（误差 <0.2px）、同类重叠被抑制/异类保留。

> 角度接近 0 是因为示例数据集是从水平框转来的（自己踩自己埋的坑，正好印证
> 「转换得不到角度」）。真实倾斜件标注后角度才会是有效值。

---

## 三、怎么用

1. 模型必须是 **ultralytics 导出的 ONNX**，且**输入尺寸固定**：

   ```cmd
   yolotool.exe export --weights best.pt --imgsz 640 --opset 12
   ```
   **不要加 `--dynamic`** —— 动态维度会让 OpenVINO 取不到输入尺寸，
   报「模型输入张量维度异常」。（已实测确认）

2. 在流程里拖入 **YOLO 检测** 模块 → 点「加载模型」选 .onnx →
   链接输入图像 → 设定置信度/IoU → 「执行」。

3. 下游取结果：

   - 判断有没有目标：`数量 > 0`
   - 取第一个目标：`X[0]`、`Y[0]`、`Width[0]`、`Height[0]`
   - 循环遍历：循环开始 → `数量` 作为上限 → 循环体内用 `X[i]`

4. **排序**（取料场景必看）

   检测框默认按置信度排，而置信度和位置无关——同一个料盘每帧顺序都可能不同，
   机械手按 `X[0]` 取料就会「随机跳」。用「输出排序」把它改成空间顺序：

   | 选项 | 效果 |
   |---|---|
   | 置信度降序 | 老行为，X[0] 是得分最高的框 |
   | **行优先(左→右)** | **默认**。从上到下成行，行内从左到右 |
   | 行优先(右→左) | 同一批行，行内从右到左 |
   | **行优先(下→上)** | **优先 Y 降序，其次 X 升序**：底部那一行先出，行内从左到右 |
   | 行优先(蛇形) | 相邻行方向相反（弓字形），机械手少走空行程 |
   | 列优先(上→下) | 从左到右成列，列内从上到下 |
   | 列优先(右→左) | 从右到左成列，列内从上到下 |
   | X升序 / Y升序 | 只按单轴排，不分组 |

   坐标方向说明（容易搞反）：Halcon/位图坐标 **Y 向下增大**，所以「Y 降序」=
   从画面**底部**往上扫；「X 升序」= 从左往右。

   **注意两件事**：

   - `最多输出框数` 的截断仍按置信度做（先取最可信的 N 个，再排序）。
     否则低分误检会先占名额，把真目标挤出去。
   - `行列容差` 默认 `0 = 自动`（框高中位数 × 0.6），换相机分辨率不用重算。
     若出现「同一行被拆成几行」就调大，「相邻两行被并成一行」就调小。

   选非置信度排序时，结果图上会画出 `#1 #2 ...`，与 `X[0]`／`X1` 一一对应，
   方便肉眼核对顺序对不对。

---

## 四、验证结果

用真实 OpenVINO 运行时 + 合成 ONNX 做了端到端验证（`D:\workbuddy工作空间\yoloV8\_ovtest`）：

| 用例 | 结果 |
|---|---|
| `[1,7,8400]` 原始输出，两个已知位置的框 | 解出 2 框，坐标 `X=200 Y=120 W=100 H=100` / `X=500 Y=320 W=60 H=40`，**与预期逐像素一致** |
| `[1,4,6]` 内置 NMS 输出 | 解出 2 框，`X=200 Y=200 W=200 H=200` / `X=480 Y=280 W=160 H=160`，**与预期一致** |
| 动态输入模型（H/W 符号化，即报 `0x0` 那类） | 自动按 metadata 定形为 640×640，解出 1 框 `X=320 Y=170 W=120 H=80`，**与预期一致** |
| 真实训练模型（640×640 静态） | 推理正常，后处理 2ms（稳态） |
| **数值对照 PyTorch** | 同一张图最高类别分数：PyTorch `0.004317278` vs 本库 `0.0043` —— 预处理与解析一致 |
| `Release|AnyCPU` 构建 | 修复前失败（CS0227），修复后通过 |
| 中文路径模型 | 自动转存后正常加载 |

> 注：验证用的示例模型 mAP50 仅 0.009（几乎没训练），所以真实图上解出 0 个框 ——
> 这是**模型本身没学会**，不是解析问题；PyTorch 对同一张图同样输出 0 个框，两者一致。

---

## 五、错误信息对照（现场自查）

| 弹窗文字 | 真正原因 | 处理 |
|---|---|---|
| `模型输入尺寸非法 0x0` / `读不到模型输入尺寸` | ONNX 是**动态输入**导出的（`--dynamic`），OpenVINO 读到的宽高是 0 | **新版已自动按 metadata 的 imgsz 定形，无需处理**；若仍报，说明模型缺 imgsz 元数据，用 `--imgsz 640` 且不加 `--dynamic` 重新导出 |
| `模型缺少 ultralytics 元数据（task 字段）` | 不是 ultralytics 导出的 ONNX（第三方转换工具生成） | 用 `export` 重新导出 |
| `不支持的模型任务类型 xxx` | task 不是 detect/obb/segment/classify | 检查模型 |
| `没有输入图像` | 「输入图像」没链接，或上游相机没出图 | 检查链接与相机 |
| `图像转换失败：Unsupported number of channels` | 图像是 4 通道（带 Alpha） | 上游转成 1 通道灰度或 3 通道彩色 |
| `模型文件不存在` / 路径乱码 | 路径错，或路径含中文且转存失败 | 新版中文路径会自动转存 `%TEMP%\YoloClsModelCache`，仍失败就换纯英文路径 |

---

## 六、已知限制

1. 分类/分割/OBB 仍走原有逻辑，本次只重做了检测路径与公共的错误处理。
2. 一个类别都没有的模型（`names` 为空）只显示类别编号。
3. `DrawReg` 会 Dispose 原图，这是库里既有行为；调用方不要再用 `OriginalImage`。
4. 动态输入模型能跑，但**每次推理前 OpenVINO 仍按元数据的 imgsz 定形**；
   若你的产线需要按图像实际尺寸推理（而非 640 定尺），那属于另一种用法，需要单独改造预处理。
