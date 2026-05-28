using HalconDotNet;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Xml.Linq;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace HalconTemplateMatcher
{
    public partial class MainWindow : Window
    {
        private readonly HWindowControl _hWindowControl;
        private HObject _currentImage;
        private HObject _roiRegion;
        private HObject _modelContours;
        private HTuple _modelId;
        private bool _hasImage;
        private bool _hasRoi;
        private bool _hasModel;
        private string _currentImagePath;
        private double _roiRow1;
        private double _roiColumn1;
        private double _roiRow2;
        private double _roiColumn2;
        private double _modelAngleStart = -3.14;
        private double _modelAngleExtent = 6.28;
        private double _partRow1;
        private double _partColumn1;
        private double _partRow2;
        private double _partColumn2;
        private bool _hasDisplayPart;
        private double _initialPartRow1;
        private double _initialPartColumn1;
        private bool _hasInitialDisplayPart;
        private bool _isPanning;
        private bool _isDrawingRoi;
        private Drawing.Point _lastPanPoint;
        private bool _showCreatedModelOverlay;
        private string _lastPixelInfoText = "坐标：-- 灰度：--";
        private readonly Forms.Timer _pixelInfoTimer;
        private readonly List<MatchOverlay> _matchOverlays = new List<MatchOverlay>();

        public MainWindow()
        {
            InitializeComponent();

            _hWindowControl = new HWindowControl
            {
                Dock = Forms.DockStyle.Fill,
                BackColor = System.Drawing.Color.FromArgb(32, 36, 42)
            };
            HalconHost.Child = _hWindowControl;
            _hWindowControl.MouseWheel += HWindowControl_MouseWheel;
            _hWindowControl.MouseDoubleClick += HWindowControl_MouseDoubleClick;
            _hWindowControl.MouseDown += HWindowControl_MouseDown;
            _hWindowControl.MouseMove += HWindowControl_MouseMove;
            _hWindowControl.MouseUp += HWindowControl_MouseUp;
            _hWindowControl.MouseEnter += HWindowControl_MouseEnter;
            _hWindowControl.MouseLeave += HWindowControl_MouseLeave;
            _hWindowControl.Resize += HWindowControl_Resize;
            _pixelInfoTimer = new Forms.Timer { Interval = 50 };
            _pixelInfoTimer.Tick += PixelInfoTimer_Tick;
            _pixelInfoTimer.Start();
            _modelId = new HTuple();
        }

        private struct MatchOverlay
        {
            public double Row;
            public double Column;
            public double Angle;
        }

        private void LoadImageButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "选择图片",
                Filter = "图片文件|*.bmp;*.jpg;*.jpeg;*.png;*.tif;*.tiff|所有文件|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            TryHalconAction("读取图片失败", () =>
            {
                HObject image;
                HOperatorSet.ReadImage(out image, dialog.FileName);
                DisposeImageAndRoi();
                _currentImage = image;
                _hasImage = true;
                _currentImagePath = dialog.FileName;
                InitializeFitDisplayPart(true);
                _showCreatedModelOverlay = false;
                _matchOverlays.Clear();
                RedrawDisplay();
                SetStatus("图片读取完成");
                ImagePathTextBlock.Text = Path.GetFileName(dialog.FileName);
            });
        }

        private void DrawRoiButton_Click(object sender, RoutedEventArgs e)
        {
            if (!RequireImage())
            {
                return;
            }

            TryHalconAction("绘制 ROI 失败", () =>
            {
                RedrawDisplay();
                HOperatorSet.SetColor(_hWindowControl.HalconWindow, "red");
                HOperatorSet.SetDraw(_hWindowControl.HalconWindow, "margin");
                HOperatorSet.SetLineWidth(_hWindowControl.HalconWindow, 2);
                SetStatus("请在图像窗口拖拽矩形 ROI，右键或确认结束");

                HTuple row1;
                HTuple column1;
                HTuple row2;
                HTuple column2;
                double savedPartRow1 = _partRow1;
                double savedPartColumn1 = _partColumn1;
                double savedPartRow2 = _partRow2;
                double savedPartColumn2 = _partColumn2;

                _isDrawingRoi = true;
                _isPanning = false;
                try
                {
                    HOperatorSet.DrawRectangle1(_hWindowControl.HalconWindow, out row1, out column1, out row2, out column2);
                }
                finally
                {
                    _isDrawingRoi = false;
                    _isPanning = false;
                    _partRow1 = savedPartRow1;
                    _partColumn1 = savedPartColumn1;
                    _partRow2 = savedPartRow2;
                    _partColumn2 = savedPartColumn2;
                    _hasDisplayPart = true;
                }

                DisposeRoi();
                HOperatorSet.GenRectangle1(out _roiRegion, row1, column1, row2, column2);
                _roiRow1 = row1.D;
                _roiColumn1 = column1.D;
                _roiRow2 = row2.D;
                _roiColumn2 = column2.D;
                _hasRoi = true;

                _showCreatedModelOverlay = false;
                _matchOverlays.Clear();
                RedrawDisplay();
                SetStatus("ROI 已绘制");
            });
        }

        private void CreateModelButton_Click(object sender, RoutedEventArgs e)
        {
            if (!RequireImage() || !RequireRoi())
            {
                return;
            }

            TryHalconAction("制作模板失败", () =>
            {
                double angleStart = ReadDouble(AngleStartTextBox.Text, -3.14, "角度起始");
                double angleExtent = ReadDouble(AngleExtentTextBox.Text, 6.28, "角度范围");

                HObject imageReduced = null;
                try
                {
                    HOperatorSet.ReduceDomain(_currentImage, _roiRegion, out imageReduced);
                    ClearModel();
                    HOperatorSet.CreateShapeModel(
                        imageReduced,
                        "auto",
                        angleStart,
                        angleExtent,
                        "auto",
                        "auto",
                        "use_polarity",
                        "auto",
                        "auto",
                        out _modelId);

                    CenterShapeModelOriginOnContours();
                    HOperatorSet.GetShapeModelContours(out _modelContours, _modelId, 1);
                    _modelAngleStart = angleStart;
                    _modelAngleExtent = angleExtent;
                    _hasModel = true;
                    ModelStatusTextBlock.Text = "模板：已创建";
                    SetStatus("模板制作完成");
                    _showCreatedModelOverlay = true;
                    _matchOverlays.Clear();
                    RedrawDisplay();
                }
                finally
                {
                    if (imageReduced != null)
                    {
                        imageReduced.Dispose();
                    }
                }
            });
        }

        private void SaveModelButton_Click(object sender, RoutedEventArgs e)
        {
            if (!RequireModel())
            {
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "保存模板",
                Filter = "HALCON 形状模板|*.shm|所有文件|*.*",
                DefaultExt = ".shm",
                AddExtension = true
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            TryHalconAction("保存模板失败", () =>
            {
                HOperatorSet.WriteShapeModel(_modelId, dialog.FileName);
                SaveModelMetadata(dialog.FileName);
                SetStatus("模板已保存");
            });
        }

        private void LoadModelButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "加载模板",
                Filter = "HALCON 形状模板|*.shm|所有文件|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            TryHalconAction("加载模板失败", () =>
            {
                ClearModel();
                HOperatorSet.ReadShapeModel(dialog.FileName, out _modelId);
                CenterShapeModelOriginOnContours();
                HOperatorSet.GetShapeModelContours(out _modelContours, _modelId, 1);
                LoadModelMetadata(dialog.FileName);
                _hasModel = true;
                ModelStatusTextBlock.Text = "模板：已加载";
                SetStatus("模板已加载");
            });
        }

        private void FindModelButton_Click(object sender, RoutedEventArgs e)
        {
            if (!RequireImage() || !RequireModel())
            {
                return;
            }

            TryHalconAction("查找模板失败", () =>
            {
                double angleStart = ReadDouble(AngleStartTextBox.Text, -3.14, "角度起始");
                double angleExtent = ReadDouble(AngleExtentTextBox.Text, 6.28, "角度范围");
                double minScore = ReadDouble(MinScoreTextBox.Text, 0.5, "最小分数");
                int numMatches = ReadInt(NumMatchesTextBox.Text, 5, "匹配数量");

                HTuple rows;
                HTuple columns;
                HTuple angles;
                HTuple scores;
                double usedMinScore = FindShapeModelWithRetry(
                    angleStart,
                    angleExtent,
                    minScore,
                    numMatches,
                    out rows,
                    out columns,
                    out angles,
                    out scores);

                _matchOverlays.Clear();
                ResultListBox.Items.Clear();

                int count = scores.Length;
                for (int i = 0; i < count; i++)
                {
                    double row = rows[i].D;
                    double column = columns[i].D;
                    double angle = angles[i].D;
                    double score = scores[i].D;
                    _matchOverlays.Add(new MatchOverlay { Row = row, Column = column, Angle = angle });
                    ResultListBox.Items.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "#{0} Row={1:F2}, Col={2:F2}, Angle={3:F3}, Score={4:F3}",
                        i + 1,
                        row,
                        column,
                        angle,
                        score));
                }

                _showCreatedModelOverlay = false;
                RedrawDisplay();
                MatchCountTextBlock.Text = "匹配：" + count;
                if (count > 0)
                {
                    SetStatus("查找完成，使用最小分数：" + usedMinScore.ToString("0.###", CultureInfo.InvariantCulture));
                }
                else
                {
                    ResultListBox.Items.Add("未找到匹配目标。请确认当前图片包含模板目标，或重新制作模板/扩大角度范围。");
                    SetStatus("未找到匹配目标，已自动降低分数重试");
                }
            });
        }

        private void ClearDisplayButton_Click(object sender, RoutedEventArgs e)
        {
            TryHalconAction("清空显示失败", () =>
            {
                _hWindowControl.HalconWindow.ClearWindow();
                _showCreatedModelOverlay = false;
                _matchOverlays.Clear();
                ResultListBox.Items.Clear();
                MatchCountTextBlock.Text = "匹配：0";
                SetStatus("显示已清空");
            });
        }

        private void DisplayImageOnly()
        {
            if (!_hasImage || _currentImage == null)
            {
                _hWindowControl.HalconWindow.ClearWindow();
                return;
            }

            if (!_hasDisplayPart)
            {
                InitializeFitDisplayPart(!_hasInitialDisplayPart);
            }

            ApplyDisplayPart();
            _hWindowControl.HalconWindow.ClearWindow();
            HOperatorSet.DispObj(_currentImage, _hWindowControl.HalconWindow);
        }

        private void RedrawDisplay()
        {
            DisplayImageOnly();
            DrawRoiOverlay();

            if (_showCreatedModelOverlay)
            {
                DrawCreatedModelOverlay();
            }

            for (int i = 0; i < _matchOverlays.Count; i++)
            {
                MatchOverlay overlay = _matchOverlays[i];
                DrawMatchOverlay(overlay.Row, overlay.Column, overlay.Angle);
            }
        }

        private void InitializeFitDisplayPart(bool saveAsInitial)
        {
            if (!_hasImage || _currentImage == null)
            {
                _hasDisplayPart = false;
                return;
            }

            HTuple width;
            HTuple height;
            HOperatorSet.GetImageSize(_currentImage, out width, out height);
            _partRow1 = 0;
            _partColumn1 = 0;
            _partRow2 = height.D - 1;
            _partColumn2 = width.D - 1;
            _hasDisplayPart = true;

            if (saveAsInitial)
            {
                _initialPartRow1 = _partRow1;
                _initialPartColumn1 = _partColumn1;
                _hasInitialDisplayPart = true;
            }

            ApplyDisplayPart();
        }

        private void ResetFitDisplay()
        {
            if (!_hasImage || _currentImage == null)
            {
                return;
            }

            if (_hasInitialDisplayPart)
            {
                HTuple width;
                HTuple height;
                HOperatorSet.GetImageSize(_currentImage, out width, out height);
                _partRow1 = _initialPartRow1;
                _partColumn1 = _initialPartColumn1;
                _partRow2 = height.D - 1;
                _partColumn2 = width.D - 1;
                _hasDisplayPart = true;
            }
            else
            {
                InitializeFitDisplayPart(true);
            }

            RedrawDisplay();
        }

        private void ApplyDisplayPart()
        {
            HOperatorSet.SetPart(_hWindowControl.HalconWindow, _partRow1, _partColumn1, _partRow2, _partColumn2);
        }

        private void HWindowControl_MouseWheel(object sender, Forms.MouseEventArgs e)
        {
            if (_isDrawingRoi || !_hasImage || _currentImage == null)
            {
                return;
            }

            if (!_hasDisplayPart)
            {
                InitializeFitDisplayPart(!_hasInitialDisplayPart);
            }

            double mouseRow;
            double mouseColumn;
            ScreenToImage(e.X, e.Y, out mouseRow, out mouseColumn);

            double factor = e.Delta > 0 ? 0.8 : 1.25;
            double currentHeight = _partRow2 - _partRow1 + 1;
            double currentWidth = _partColumn2 - _partColumn1 + 1;
            double newHeight = Math.Max(8, currentHeight * factor);
            double newWidth = Math.Max(8, currentWidth * factor);
            double relativeRow = (mouseRow - _partRow1) / currentHeight;
            double relativeColumn = (mouseColumn - _partColumn1) / currentWidth;

            _partRow1 = mouseRow - relativeRow * newHeight;
            _partRow2 = _partRow1 + newHeight - 1;
            _partColumn1 = mouseColumn - relativeColumn * newWidth;
            _partColumn2 = _partColumn1 + newWidth - 1;
            RedrawDisplay();
        }

        private void HWindowControl_MouseDoubleClick(object sender, Forms.MouseEventArgs e)
        {
            if (_isDrawingRoi)
            {
                return;
            }

            if (e.Button == Forms.MouseButtons.Left)
            {
                ResetFitDisplay();
            }
        }

        private void HWindowControl_MouseDown(object sender, Forms.MouseEventArgs e)
        {
            if (_isDrawingRoi || e.Button != Forms.MouseButtons.Left || !_hasImage)
            {
                return;
            }

            _hWindowControl.Focus();
            _isPanning = true;
            _lastPanPoint = e.Location;
        }

        private void HWindowControl_MouseMove(object sender, Forms.MouseEventArgs e)
        {
            if (!_isDrawingRoi)
            {
                UpdatePixelInfoFromWindowPosition(e.X, e.Y);
            }

            if (_isDrawingRoi || !_isPanning || !_hasImage || !_hasDisplayPart)
            {
                return;
            }

            int windowWidth = Math.Max(1, _hWindowControl.Width);
            int windowHeight = Math.Max(1, _hWindowControl.Height);
            double rowPerPixel = (_partRow2 - _partRow1 + 1) / windowHeight;
            double columnPerPixel = (_partColumn2 - _partColumn1 + 1) / windowWidth;
            double deltaColumn = (_lastPanPoint.X - e.X) * columnPerPixel;
            double deltaRow = (_lastPanPoint.Y - e.Y) * rowPerPixel;

            _partRow1 += deltaRow;
            _partRow2 += deltaRow;
            _partColumn1 += deltaColumn;
            _partColumn2 += deltaColumn;
            _lastPanPoint = e.Location;
            RedrawDisplay();
        }

        private void HWindowControl_MouseUp(object sender, Forms.MouseEventArgs e)
        {
            if (_isDrawingRoi)
            {
                return;
            }

            if (e.Button == Forms.MouseButtons.Left)
            {
                _isPanning = false;
            }
        }

        private void HWindowControl_MouseEnter(object sender, EventArgs e)
        {
            _hWindowControl.Focus();
        }

        private void HWindowControl_MouseLeave(object sender, EventArgs e)
        {
            SetPixelInfoText("坐标：-- 灰度：--");
        }

        private void PixelInfoTimer_Tick(object sender, EventArgs e)
        {
            if (_isDrawingRoi)
            {
                return;
            }

            Drawing.Point clientPoint = _hWindowControl.PointToClient(Forms.Cursor.Position);
            if (!_hWindowControl.ClientRectangle.Contains(clientPoint))
            {
                SetPixelInfoText("坐标：-- 灰度：--");
                return;
            }

            UpdatePixelInfoFromWindowPosition(clientPoint.X, clientPoint.Y);
        }

        private void HWindowControl_Resize(object sender, EventArgs e)
        {
            if (_hasImage && _hasDisplayPart)
            {
                RedrawDisplay();
            }
        }

        private void ScreenToImage(int x, int y, out double row, out double column)
        {
            int windowWidth = Math.Max(1, _hWindowControl.Width);
            int windowHeight = Math.Max(1, _hWindowControl.Height);
            double partWidth = _partColumn2 - _partColumn1 + 1;
            double partHeight = _partRow2 - _partRow1 + 1;

            column = _partColumn1 + x * partWidth / windowWidth;
            row = _partRow1 + y * partHeight / windowHeight;
        }

        private void UpdatePixelInfoFromWindowPosition(int x, int y)
        {
            if (!_hasImage || _currentImage == null || !_hasDisplayPart)
            {
                SetPixelInfoText("坐标：-- 灰度：--");
                return;
            }

            double row;
            double column;
            ScreenToImage(x, y, out row, out column);
            UpdatePixelInfo(row, column);
        }

        private void UpdatePixelInfo(double rowDouble, double columnDouble)
        {
            if (!_hasImage || _currentImage == null || !_hasDisplayPart)
            {
                SetPixelInfoText("坐标：-- 灰度：--");
                return;
            }

            try
            {
                int row = (int)Math.Floor(rowDouble);
                int column = (int)Math.Floor(columnDouble);

                HTuple width;
                HTuple height;
                HOperatorSet.GetImageSize(_currentImage, out width, out height);
                if (row < 0 || column < 0 || row >= height.I || column >= width.I)
                {
                    SetPixelInfoText("坐标：-- 灰度：--");
                    return;
                }

                HTuple grayValue;
                HOperatorSet.GetGrayval(_currentImage, row, column, out grayValue);
                SetPixelInfoText(string.Format(
                    CultureInfo.InvariantCulture,
                    "坐标：Row={0}, Col={1} 灰度：{2}",
                    row,
                    column,
                    FormatGrayValue(grayValue)));
            }
            catch (HOperatorException)
            {
                SetPixelInfoText("坐标：-- 灰度：--");
            }
        }

        private void SetPixelInfoText(string text)
        {
            if (_lastPixelInfoText == text)
            {
                return;
            }

            _lastPixelInfoText = text;
            PixelInfoTextBlock.Text = text;
        }

        private string FormatGrayValue(HTuple grayValue)
        {
            if (grayValue == null || grayValue.Length == 0)
            {
                return "--";
            }

            if (grayValue.Length == 1)
            {
                return FormatGrayElement(grayValue[0]);
            }

            var values = new string[grayValue.Length];
            for (int i = 0; i < grayValue.Length; i++)
            {
                values[i] = FormatGrayElement(grayValue[i]);
            }

            return "[" + string.Join(", ", values) + "]";
        }

        private string FormatGrayElement(HTupleElements value)
        {
            double number = value.D;
            double rounded = Math.Round(number);
            if (Math.Abs(number - rounded) < 0.000001)
            {
                return ((long)rounded).ToString(CultureInfo.InvariantCulture);
            }

            return number.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private void DrawRoiOverlay()
        {
            if (!_hasRoi || _roiRegion == null)
            {
                return;
            }

            HOperatorSet.SetColor(_hWindowControl.HalconWindow, "red");
            HOperatorSet.SetDraw(_hWindowControl.HalconWindow, "margin");
            HOperatorSet.SetLineWidth(_hWindowControl.HalconWindow, 2);
            HOperatorSet.DispObj(_roiRegion, _hWindowControl.HalconWindow);
        }

        private void CenterShapeModelOriginOnContours()
        {
            HObject contours = null;
            try
            {
                HOperatorSet.GetShapeModelContours(out contours, _modelId, 1);

                HTuple area;
                HTuple row;
                HTuple column;
                HTuple pointOrder;
                HOperatorSet.AreaCenterXld(contours, out area, out row, out column, out pointOrder);

                double totalWeight = 0;
                double weightedRow = 0;
                double weightedColumn = 0;

                for (int i = 0; i < row.Length; i++)
                {
                    double weight = 1.0;
                    if (area.Length > i)
                    {
                        weight = Math.Abs(area[i].D);
                        if (weight < 0.000001)
                        {
                            weight = 1.0;
                        }
                    }

                    weightedRow += row[i].D * weight;
                    weightedColumn += column[i].D * weight;
                    totalWeight += weight;
                }

                if (totalWeight > 0)
                {
                    HOperatorSet.SetShapeModelOrigin(_modelId, weightedRow / totalWeight, weightedColumn / totalWeight);
                }
            }
            finally
            {
                if (contours != null)
                {
                    contours.Dispose();
                }
            }
        }

        private void DrawCreatedModelOverlay()
        {
            if (_modelContours == null)
            {
                return;
            }

            HObject contoursAffine = null;
            try
            {
                HTuple originRow;
                HTuple originColumn;
                HOperatorSet.GetShapeModelOrigin(_modelId, out originRow, out originColumn);

                double centerRow = (_roiRow1 + _roiRow2) / 2.0 + originRow.D;
                double centerColumn = (_roiColumn1 + _roiColumn2) / 2.0 + originColumn.D;
                HTuple homMat2D;

                HOperatorSet.VectorAngleToRigid(0, 0, 0, centerRow, centerColumn, 0, out homMat2D);
                HOperatorSet.AffineTransContourXld(_modelContours, out contoursAffine, homMat2D);

                HOperatorSet.SetColor(_hWindowControl.HalconWindow, "green");
                HOperatorSet.SetDraw(_hWindowControl.HalconWindow, "margin");
                HOperatorSet.SetLineWidth(_hWindowControl.HalconWindow, 2);
                HOperatorSet.DispObj(contoursAffine, _hWindowControl.HalconWindow);
            }
            finally
            {
                if (contoursAffine != null)
                {
                    contoursAffine.Dispose();
                }
            }
        }

        private void DrawMatchOverlay(double row, double column, double angle)
        {
            HObject contoursAffine = null;
            HObject cross = null;
            try
            {
                HOperatorSet.SetColor(_hWindowControl.HalconWindow, "green");
                HOperatorSet.SetLineWidth(_hWindowControl.HalconWindow, 2);

                if (_modelContours != null)
                {
                    HTuple homMat2D;
                    HOperatorSet.VectorAngleToRigid(0, 0, 0, row, column, angle, out homMat2D);
                    HOperatorSet.AffineTransContourXld(_modelContours, out contoursAffine, homMat2D);
                    HOperatorSet.DispObj(contoursAffine, _hWindowControl.HalconWindow);
                }

                HOperatorSet.SetColor(_hWindowControl.HalconWindow, "red");
                HOperatorSet.GenCrossContourXld(out cross, row, column, 32, angle);
                HOperatorSet.DispObj(cross, _hWindowControl.HalconWindow);
            }
            finally
            {
                if (contoursAffine != null)
                {
                    contoursAffine.Dispose();
                }

                if (cross != null)
                {
                    cross.Dispose();
                }
            }
        }

        private double FindShapeModelWithRetry(
            double angleStart,
            double angleExtent,
            double minScore,
            int numMatches,
            out HTuple rows,
            out HTuple columns,
            out HTuple angles,
            out HTuple scores)
        {
            double[] retryScores =
            {
                minScore,
                Math.Min(minScore, 0.3),
                Math.Min(minScore, 0.1)
            };

            rows = new HTuple();
            columns = new HTuple();
            angles = new HTuple();
            scores = new HTuple();

            double usedMinScore = minScore;
            for (int i = 0; i < retryScores.Length; i++)
            {
                usedMinScore = retryScores[i];
                HOperatorSet.FindShapeModel(
                    _currentImage,
                    _modelId,
                    angleStart,
                    angleExtent,
                    usedMinScore,
                    numMatches,
                    0.5,
                    "least_squares",
                    0,
                    0.9,
                    out rows,
                    out columns,
                    out angles,
                    out scores);

                if (scores.Length > 0)
                {
                    return usedMinScore;
                }
            }

            return usedMinScore;
        }

        private void SaveModelMetadata(string modelPath)
        {
            string metadataPath = GetModelMetadataPath(modelPath);
            var document = new XDocument(
                new XElement("ShapeModel",
                    new XElement("AngleStart", _modelAngleStart.ToString("R", CultureInfo.InvariantCulture)),
                    new XElement("AngleExtent", _modelAngleExtent.ToString("R", CultureInfo.InvariantCulture))));

            document.Save(metadataPath);
        }

        private void LoadModelMetadata(string modelPath)
        {
            string metadataPath = GetModelMetadataPath(modelPath);
            if (!File.Exists(metadataPath))
            {
                _modelAngleStart = ReadDouble(AngleStartTextBox.Text, -3.14, "角度起始");
                _modelAngleExtent = ReadDouble(AngleExtentTextBox.Text, 6.28, "角度范围");
                return;
            }

            var document = XDocument.Load(metadataPath);
            XElement root = document.Root;
            if (root == null)
            {
                return;
            }

            XElement angleStartElement = root.Element("AngleStart");
            XElement angleExtentElement = root.Element("AngleExtent");
            if (angleStartElement != null)
            {
                _modelAngleStart = ReadDouble(angleStartElement.Value, -3.14, "角度起始");
                AngleStartTextBox.Text = _modelAngleStart.ToString("R", CultureInfo.InvariantCulture);
            }

            if (angleExtentElement != null)
            {
                _modelAngleExtent = ReadDouble(angleExtentElement.Value, 6.28, "角度范围");
                AngleExtentTextBox.Text = _modelAngleExtent.ToString("R", CultureInfo.InvariantCulture);
            }
        }

        private string GetModelMetadataPath(string modelPath)
        {
            return modelPath + ".xml";
        }

        private bool RequireImage()
        {
            if (_hasImage && _currentImage != null)
            {
                return true;
            }

            MessageBox.Show(this, "请先读取图片。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        private bool RequireRoi()
        {
            if (_hasRoi && _roiRegion != null)
            {
                return true;
            }

            MessageBox.Show(this, "请先绘制 ROI。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        private bool RequireModel()
        {
            if (_hasModel)
            {
                return true;
            }

            MessageBox.Show(this, "请先制作或加载模板。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        private double ReadDouble(string text, double defaultValue, string name)
        {
            double value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
            {
                return value;
            }

            throw new InvalidOperationException(name + " 参数格式不正确，示例：" + defaultValue.ToString(CultureInfo.InvariantCulture));
        }

        private int ReadInt(string text, int defaultValue, string name)
        {
            int value;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0)
            {
                return value;
            }

            throw new InvalidOperationException(name + " 参数格式不正确，示例：" + defaultValue.ToString(CultureInfo.InvariantCulture));
        }

        private void TryHalconAction(string errorTitle, Action action)
        {
            try
            {
                action();
            }
            catch (HOperatorException ex)
            {
                MessageBox.Show(this, ex.Message, errorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus(errorTitle);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, errorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus(errorTitle);
            }
        }

        private void SetStatus(string message)
        {
            StatusTextBlock.Text = message;
        }

        private void DisposeImageAndRoi()
        {
            if (_currentImage != null)
            {
                _currentImage.Dispose();
                _currentImage = null;
            }

            _hasImage = false;
            _currentImagePath = null;
            _hasDisplayPart = false;
            _hasInitialDisplayPart = false;
            _isPanning = false;
            _isDrawingRoi = false;
            _showCreatedModelOverlay = false;
            _matchOverlays.Clear();
            DisposeRoi();
            ResultListBox.Items.Clear();
            MatchCountTextBlock.Text = "匹配：0";
        }

        private void DisposeRoi()
        {
            if (_roiRegion != null)
            {
                _roiRegion.Dispose();
                _roiRegion = null;
            }

            _hasRoi = false;
        }

        private void ClearModel()
        {
            if (_hasModel)
            {
                HOperatorSet.ClearShapeModel(_modelId);
            }

            if (_modelContours != null)
            {
                _modelContours.Dispose();
                _modelContours = null;
            }

            _modelId = new HTuple();
            _hasModel = false;
            ModelStatusTextBlock.Text = "模板：无";
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _pixelInfoTimer.Stop();
            _pixelInfoTimer.Dispose();
            DisposeImageAndRoi();
            ClearModel();
            _hWindowControl.Dispose();
        }
    }
}
