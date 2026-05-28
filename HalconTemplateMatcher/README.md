# HALCON 模板匹配 WPF Demo

这是一个基于 WPF + HALCON 21.05 的形状模板匹配示例工程。

## 环境要求

- Windows x64
- .NET Framework 4.8
- HALCON 21.05 Progress
- 已配置 `HALCONROOT` 和 HALCON 运行时环境变量

当前工程通过 `$(HALCONROOT)\bin\dotnet35\halcondotnet.dll` 引用 HALCON .NET 封装，并固定使用 x64 平台。

## 使用流程

1. 打开 `HalconTemplateMatcher.sln`。
2. 选择 `Debug|x64` 或 `Release|x64` 编译。
3. 运行程序后点击“读取图片”。
4. 点击“绘制ROI”，在 HALCON 显示窗口中拖拽矩形区域。
5. 点击“制作模板”。
6. 点击“查找模板”查看匹配结果。
7. 可使用“保存模板”和“加载模板”复用 `.shm` 模板文件。

## 默认参数

- 形状模板：`CreateShapeModel`
- 匹配算子：`FindShapeModel`
- 最小分数：`0.5`
- 角度起始：`-3.14`
- 角度范围：`6.28`
- 匹配数量：`5`
