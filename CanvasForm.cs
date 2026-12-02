#pragma warning disable
using Steel_AI.Data;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Steel_AI
{
    public partial class CanvasForm : Form
    {
        private const int CanvasSize = 280;
        private const int CollectTarget = 20;   // drawings per digit we're aiming for

        private Bitmap canvasBitmap;
        private Graphics canvasGraphics;
        private bool isDrawing = false;
        private PictureBox picCanvas;
        private ComboBox numDigit;
        private Button btnClear;
        private Button btnSave;
        private Button btnPredict;
        private Label lblStatus;
        private Button btnTrain;
        private CheckBox chkCollect;
        private Point lastPoint;

        // How many drawings of each digit are saved in my_custom_digits.csv.
        private readonly int[] savedCounts = new int[10];

        // The trained model, loaded once and reused (reloaded if the file changes).
        private NeuralNetwork? cachedModel;
        private DateTime cachedModelTime;

        public CanvasForm()
        {
            InitializeComponent();

            btnClear.Click += btnClear_Click;
            btnSave.Click += btnSave_Click;
            btnPredict.Click += btnPredict_Click;
            btnTrain.Click += btnTrain_Click;
            chkCollect.CheckedChanged += chkCollect_CheckedChanged;

            // Create 280x280 drawing bitmap
            canvasBitmap = new Bitmap(CanvasSize, CanvasSize);
            canvasGraphics = Graphics.FromImage(canvasBitmap);
            canvasGraphics.Clear(Color.Black);
            canvasGraphics.SmoothingMode = SmoothingMode.AntiAlias;

            picCanvas.Image = canvasBitmap;

            // Wire mouse events
            picCanvas.MouseDown += PicCanvas_MouseDown;
            picCanvas.MouseMove += PicCanvas_MouseMove;
            picCanvas.MouseUp += (s, e) => isDrawing = false;

            LoadSavedCounts();
            lblStatus.Text = $"Draw a digit, pick its label, then Save or Predict. Saved so far: {savedCounts.Sum()}";
        }

        private void PicCanvas_MouseDown(object sender, MouseEventArgs e)
        {
            isDrawing = true;
            lastPoint = e.Location;
        }

        private void PicCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (isDrawing)
            {
                // Thick white pen. After the drawing is shrunk to 20 pixels tall,
                // a ~22px stroke ends up about as thick as an MNIST pen stroke.
                using (Pen pen = new Pen(Color.White, 22f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    canvasGraphics.DrawLine(pen, lastPoint, e.Location);
                }
                lastPoint = e.Location;
                picCanvas.Invalidate();
            }
        }

        private void btnClear_Click(object sender, EventArgs e)
        {
            ClearCanvas();
            lblStatus.Text = chkCollect.Checked ? CollectPrompt() : "Canvas cleared.";
        }

        private void ClearCanvas()
        {
            canvasGraphics.Clear(Color.Black);
            picCanvas.Invalidate();
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            int targetDigit = numDigit.SelectedIndex;
            if (targetDigit < 0)
            {
                // Before, this saved a row labelled -1, which the loader then threw away.
                lblStatus.Text = "Pick which digit you drew first (the box at the top right).";
                return;
            }

            double[] pixels = GetCanvasPixelArray();
            if (pixels.All(p => p == 0))
            {
                lblStatus.Text = "The canvas is empty. Draw a digit first.";
                return;
            }

            // Create line string: "label,pixel0,pixel1,..."
            string csvRow = targetDigit + "," + string.Join(",",
                pixels.Select(p => (p * 255.0).ToString("F0", CultureInfo.InvariantCulture)));

            string filePath = DataPaths.CustomDigitsCsv;
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.AppendAllLines(filePath, new[] { csvRow });
            savedCounts[targetDigit]++;

            ClearCanvas();

            if (chkCollect.Checked)
            {
                AdvanceCollectDigit(targetDigit);
            }
            else
            {
                lblStatus.Text = $"Saved a '{targetDigit}' ({savedCounts[targetDigit]} of that digit so far).";
            }
        }

        // ---------------------------------------------------------------
        // Collect mode: walks you through drawing 20 of every digit.
        // Tick "Collect", draw the digit it asks for, Save, repeat.
        // Variety matters more than neatness: big, small, slanted, sloppy.
        // ---------------------------------------------------------------

        private void chkCollect_CheckedChanged(object sender, EventArgs e)
        {
            if (!chkCollect.Checked)
            {
                lblStatus.Text = "Collect mode off.";
                return;
            }
            AdvanceCollectDigit(-1);
        }

        /// <summary>Moves to the next digit (after the last one) that still needs drawings.</summary>
        private void AdvanceCollectDigit(int lastDigit)
        {
            for (int step = 1; step <= 10; step++)
            {
                int digit = (lastDigit + step + 10) % 10;
                if (savedCounts[digit] < CollectTarget)
                {
                    numDigit.SelectedIndex = digit;
                    lblStatus.Text = CollectPrompt();
                    return;
                }
            }

            chkCollect.Checked = false;
            lblStatus.Text = $"Done! Every digit has {CollectTarget}+ drawings. Click Train.";
        }

        private string CollectPrompt()
        {
            int digit = numDigit.SelectedIndex;
            return $"Draw a {digit}  ({savedCounts[digit]} of {CollectTarget} saved). Save when happy, Clear to redo.";
        }

        private void LoadSavedCounts()
        {
            Array.Clear(savedCounts);
            if (!File.Exists(DataPaths.CustomDigitsCsv)) return;

            foreach (string line in File.ReadLines(DataPaths.CustomDigitsCsv))
            {
                int comma = line.IndexOf(',');
                if (comma > 0 && int.TryParse(line.AsSpan(0, comma), out int label) && label is >= 0 and <= 9)
                {
                    savedCounts[label]++;
                }
            }
        }

        // ---------------------------------------------------------------

        private void btnPredict_Click(object sender, EventArgs e)
        {
            NeuralNetwork? network = LoadModel();
            if (network == null)
            {
                lblStatus.Text = "No trained model found! Click Train first.";
                return;
            }

            // Get 784 normalized pixel inputs from canvas
            double[] inputPixels = GetCanvasPixelArray();

            // Run Forward Propagation
            double[] outputActivations = Algorithm.ForwardPropagation(network.Layers, inputPixels);

            // Rank the digits by how strongly their output neuron fired.
            int[] ranked = Enumerable.Range(0, 10).OrderByDescending(d => outputActivations[d]).ToArray();
            lblStatus.Text =
                $"Prediction: {ranked[0]} ({outputActivations[ranked[0]] * 100:F1}%)   " +
                $"runner-up: {ranked[1]} ({outputActivations[ranked[1]] * 100:F1}%)";
        }

        /// <summary>Loads the model once and keeps it, instead of re-reading the JSON on every Predict.</summary>
        private NeuralNetwork? LoadModel()
        {
            string modelPath = DataPaths.DigitModelPath;
            if (!File.Exists(modelPath)) return null;

            DateTime fileTime = File.GetLastWriteTimeUtc(modelPath);
            if (cachedModel == null || fileTime != cachedModelTime)
            {
                cachedModel = NetworkState.LoadNetworkState(modelPath);
                cachedModelTime = fileTime;
            }
            return cachedModel;
        }

        private async void btnTrain_Click(object sender, EventArgs e)
        {
            SetButtonsEnabled(false);
            lblStatus.Text = "Training... (with MNIST downloaded this takes a few minutes)";

            // Train on a background thread. Before, training ran on the UI thread,
            // so the window froze ("Not Responding") until it finished.
            // BeginInvoke hands each progress line back to the UI thread, because
            // only the UI thread is allowed to touch the label.
            int result = await Task.Run(() =>
                DigitsProgram.Run(new[] { "digits" }, line =>
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        BeginInvoke(() => lblStatus.Text = line.Trim());
                    }
                }));

            cachedModel = null; // pick up the freshly trained model on the next Predict
            SetButtonsEnabled(true);
            lblStatus.Text = result == 0
                ? "Training complete! Draw a digit and click Predict."
                : "Training couldn't start: no data. Save drawings or download MNIST first.";
        }

        private void SetButtonsEnabled(bool enabled)
        {
            btnTrain.Enabled = btnSave.Enabled = btnPredict.Enabled = btnClear.Enabled = chkCollect.Enabled = enabled;
        }

        private void InitializeComponent()
        {
            picCanvas = new PictureBox();
            numDigit = new ComboBox();
            btnClear = new Button();
            btnSave = new Button();
            btnPredict = new Button();
            lblStatus = new Label();
            btnTrain = new Button();
            chkCollect = new CheckBox();
            ((System.ComponentModel.ISupportInitialize)picCanvas).BeginInit();
            SuspendLayout();
            //
            // Layout: buttons on top, canvas in the middle, buttons and status below.
            // (Before, the buttons and status label sat ON TOP of the canvas, so you
            // couldn't draw in those spots.)
            //
            // btnTrain
            //
            btnTrain.Location = new Point(0, 6);
            btnTrain.Name = "btnTrain";
            btnTrain.Size = new Size(94, 29);
            btnTrain.TabIndex = 0;
            btnTrain.Text = "Train";
            btnTrain.UseVisualStyleBackColor = true;
            //
            // btnClear
            //
            btnClear.Location = new Point(100, 6);
            btnClear.Name = "btnClear";
            btnClear.Size = new Size(94, 29);
            btnClear.TabIndex = 1;
            btnClear.Text = "Clear";
            btnClear.UseVisualStyleBackColor = true;
            //
            // numDigit
            //
            numDigit.DropDownStyle = ComboBoxStyle.DropDownList;
            numDigit.FormattingEnabled = true;
            numDigit.Items.AddRange(new object[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" });
            numDigit.Location = new Point(199, 7);
            numDigit.Name = "numDigit";
            numDigit.Size = new Size(81, 28);
            numDigit.TabIndex = 2;
            //
            // picCanvas
            //
            picCanvas.BackColor = Color.Black;
            picCanvas.Location = new Point(0, 41);
            picCanvas.Name = "picCanvas";
            picCanvas.Size = new Size(CanvasSize, CanvasSize);
            picCanvas.TabIndex = 3;
            picCanvas.TabStop = false;
            //
            // btnSave
            //
            btnSave.Location = new Point(0, 327);
            btnSave.Name = "btnSave";
            btnSave.Size = new Size(94, 29);
            btnSave.TabIndex = 4;
            btnSave.Text = "Save";
            btnSave.UseVisualStyleBackColor = true;
            //
            // chkCollect
            //
            chkCollect.AutoSize = true;
            chkCollect.Location = new Point(104, 331);
            chkCollect.Name = "chkCollect";
            chkCollect.TabIndex = 5;
            chkCollect.Text = "Collect";
            chkCollect.UseVisualStyleBackColor = true;
            //
            // btnPredict
            //
            btnPredict.Location = new Point(186, 327);
            btnPredict.Name = "btnPredict";
            btnPredict.Size = new Size(94, 29);
            btnPredict.TabIndex = 6;
            btnPredict.Text = "Predict";
            btnPredict.UseVisualStyleBackColor = true;
            //
            // lblStatus
            //
            lblStatus.AutoSize = false;
            lblStatus.BackColor = Color.White;
            lblStatus.Font = new Font("Segoe UI", 8F, FontStyle.Regular, GraphicsUnit.Point, 0);
            lblStatus.Location = new Point(0, 362);
            lblStatus.Name = "lblStatus";
            lblStatus.Size = new Size(280, 36);
            lblStatus.TabIndex = 7;
            //
            // CanvasForm
            //
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ClientSize = new Size(282, 400);
            Controls.Add(btnTrain);
            Controls.Add(btnClear);
            Controls.Add(numDigit);
            Controls.Add(picCanvas);
            Controls.Add(btnSave);
            Controls.Add(chkCollect);
            Controls.Add(btnPredict);
            Controls.Add(lblStatus);
            Name = "CanvasForm";
            Text = "Steel AI";
            ((System.ComponentModel.ISupportInitialize)picCanvas).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>
        /// Turns the 280x280 canvas into the 784 numbers the network reads:
        /// grab each pixel's brightness, then let DigitPreprocessor crop, scale
        /// and center it the way MNIST digits are.
        /// </summary>
        public double[] GetCanvasPixelArray()
        {
            int w = canvasBitmap.Width, h = canvasBitmap.Height;
            var brightness = new double[w * h];

            // LockBits copies all the pixels out in one go. GetPixel works too, but
            // it's very slow when you call it 78,400 times.
            var rect = new Rectangle(0, 0, w, h);
            BitmapData data = canvasBitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var bytes = new byte[data.Stride * h];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * data.Stride + x * 4; // bytes are Blue, Green, Red, Alpha
                        brightness[y * w + x] = (bytes[i] + bytes[i + 1] + bytes[i + 2]) / 3.0 / 255.0;
                    }
                }
            }
            finally
            {
                canvasBitmap.UnlockBits(data);
            }

            return DigitPreprocessor.ToMnistStyle(brightness, w, h);
        }
    }
}
