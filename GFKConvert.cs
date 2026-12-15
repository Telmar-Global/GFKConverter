using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using System.IO;

namespace GFKConverter
{
    public partial class GFKConvert : Form
    {
        public GFKConvert()
        {
            InitializeComponent();
            textGfkDir.Text  = Properties.Settings.Default.GFKFileDirectory;
            txtGFKProcessed.Text=Properties.Settings.Default.GFKProcessedDirectory;
            textGFFDir.Text = Properties.Settings.Default.GFFDirectory;
        }

        private void button1_Click(object sender, EventArgs e)
        {
            MessageBox.Show("Setings cannot be changed here, please edit config file manually");
            //string newdir=ChangeDirectory(Properties.Settings.Default.GFKFileDirectory, textGfkDir,"Select directory for GFK input files");
            //if (!String.IsNullOrEmpty(newdir))
            //{
            //    Properties.Settings.Default.GFKFileDirectory = newdir;
            //    Properties.Settings.Default.Save();
            //}
        }

        private string ChangeDirectory(string p, TextBox textDir, string dialogText)
        {
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = dialogText ;
            dlg.SelectedPath = p;
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                textDir.Text = dlg.SelectedPath;
                return dlg.SelectedPath;
            }
            return "";
        }

        private void button3_Click(object sender, EventArgs e)
        {
            MessageBox.Show("Seetings cannot be changed here, please edit config file manually");

            //string newdir = ChangeDirectory(Properties.Settings.Default.GFFDirectory , textGFFDir , "Select directory for GFF files");
            //if (!String.IsNullOrEmpty(newdir))
            //{
            //    Properties.Settings.Default.GFFDirectory  = newdir;
            //    Properties.Settings.Default.Save();

            //}

        }

        private void button6_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void textGfkDir_TextChanged(object sender, EventArgs e)
        {
            showAvailableFiles();
        }

        private static void CollectAvailableFiles(string directory, out List<string> fileNames, out List<DateTime> dates)
        {
            fileNames = new List<string>();
            HashSet<DateTime> dateSet = new HashSet<DateTime>();
            foreach (string path in Directory.GetFiles(directory, "*.*"))
            {
                string fileName = Path.GetFileName(path);
                fileNames.Add(fileName);
                DateTime fileDate;
                if (GFKBatchConverter.TryParseJulianFileDate(fileName, out fileDate))
                    dateSet.Add(fileDate.Date);
            }
            dates = new List<DateTime>(dateSet);
            dates.Sort();
        }

        public static bool TryGetFilesToProcessForDate(string gfkDirectory, DateTime date, out List<string> filesToProcess)
        {
            filesToProcess = new List<string>();
            List<string> fileNames;
            List<DateTime> dates;
            CollectAvailableFiles(gfkDirectory, out fileNames, out dates);

            string dateText = date.ToString("dd-MM-yyyy");
            bool dateFound = false;
            foreach (DateTime availableDate in dates)
            {
                if (availableDate.ToString("dd-MM-yyyy") == dateText)
                {
                    dateFound = true;
                    break;
                }
            }
            if (!dateFound)
                return false;

            foreach (string fileName in fileNames)
            {
                DateTime fileDate;
                if (GFKBatchConverter.TryParseJulianFileDate(fileName, out fileDate) && fileDate.Date == date.Date)
                    filesToProcess.Add(Path.Combine(gfkDirectory, fileName));
            }
            return true;
        }

        private void showAvailableFiles()
        {
            listFiles.Items.Clear();
            lbDates.Items.Clear();
            btnUniverse.Enabled = false;
            try
            {
                List<string> fileNames;
                List<DateTime> dates;
                CollectAvailableFiles(textGfkDir.Text, out fileNames, out dates);
                foreach (string fileName in fileNames)
                    listFiles.Items.Add(fileName);
                foreach (DateTime date in dates)
                    lbDates.Items.Add(date.ToString("dd-MM-yyyy"));
            }
            catch { }
        }

        private List<DateTime> GetSelectedDates()
        {
            List<DateTime> dates = new List<DateTime>();
            foreach (object item in lbDates.SelectedItems)
            {
                DateTime date;
                if (DateTime.TryParseExact(item.ToString(), "dd-MM-yyyy",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out date))
                    dates.Add(date);
            }
            return dates;
        }

        private void SelectFilesForDates(List<DateTime> dates)
        {
            HashSet<DateTime> dateSet = new HashSet<DateTime>();
            foreach (DateTime date in dates)
                dateSet.Add(date.Date);

            listFiles.ClearSelected();
            for (int i = 0; i < listFiles.Items.Count; i++)
            {
                string listFileName = listFiles.Items[i].ToString();
                DateTime fileDate;
                if (GFKBatchConverter.TryParseJulianFileDate(listFileName, out fileDate) && dateSet.Contains(fileDate.Date))
                    listFiles.SetSelected(i, true);
            }
        }

        private List<string> GetSelectedFilesToProcess()
        {
            List<string> filesToProcess = new List<string>();
            foreach (string fileName in listFiles.SelectedItems)
            {
                filesToProcess.Add(Path.Combine(textGfkDir.Text, fileName));
            }
            return filesToProcess;
        }

        private void cmdProcessToIntermediate_Click(object sender, EventArgs e)
        {
            GFKBatchConverter.OpenLog();
            try
            {
                List<DateTime> selectedDates = GetSelectedDates();
                bool excludeStation0 = chkExcludeStation0.Checked;
                if (selectedDates.Count > 1)
                {
                    int failed = 0;
                    foreach (DateTime date in selectedDates)
                    {
                        List<string> filesForDate;
                        if (!TryGetFilesToProcessForDate(textGfkDir.Text, date, out filesForDate)
                            || GFKBatchConverter.Convertfiles(filesForDate, false, excludeStation0) != 0)
                            failed++;
                    }
                    if (failed == 0)
                        MessageBox.Show("Processing complete");
                    else
                        MessageBox.Show("Processing finished with " + failed + " date(s) that failed.");
                    showAvailableFiles();
                    return;
                }

                List<string> filesToProcess = GetSelectedFilesToProcess();
                GFKBatchConverter.Convertfiles(filesToProcess, true, excludeStation0);
                showAvailableFiles();
            }
            finally
            {
                GFKBatchConverter.CloseLog();
            }
        }

        private void btnGFKProcessed_Click(object sender, EventArgs e)
        {
            MessageBox.Show("Setings cannot be changed here, please edit config file manually");

            //string newdir = ChangeDirectory(Properties.Settings.Default.GFKProcessedDirectory ,txtGFKProcessed , "Select directory for GFK processed files");
            //if (!String.IsNullOrEmpty(newdir))
            //{
            //    Properties.Settings.Default.GFKProcessedDirectory  = newdir;
            //    Properties.Settings.Default.Save();
            //}

        }

        private void button1_Click_1(object sender, EventArgs e)
        {

        }

        private void btnGFKProcessed_Click_1(object sender, EventArgs e)
        {

        }

        private void listFiles_Click(object sender, EventArgs e)
        {
            
        }

        private void lbDates_SelectedIndexChanged(object sender, EventArgs e)
        {
            List<DateTime> selectedDates = GetSelectedDates();
            btnUniverse.Enabled = selectedDates.Count == 1;
            if (selectedDates.Count == 0)
                return;

            SelectFilesForDates(selectedDates);

            if (selectedDates.Count > 1)
            {
                tvDemo.Nodes.Clear();
                txtInfo.Text = selectedDates.Count + " dates selected";
                return;
            }

            DateTime date = selectedDates[0];
            string julianDate = date.ToString("yy") + date.DayOfYear.ToString("000");
            txtInfo.Text = julianDate;

            string fileExtension = "0" + julianDate.Substring(0, 2);
            string fileName = "STAMDEF" + julianDate.Substring(julianDate.Length - 3) + "." + fileExtension;
            string fullPath = Path.Combine(Properties.Settings.Default.GFKFileDirectory, fileName);
            if (File.Exists(fullPath))
            {
                txtInfo.Text = fullPath;
                PopulateDemoTree(fullPath);
            }
            else
            {
                txtInfo.Text = "No file found";
                tvDemo.Nodes.Clear();
            }
        }

        private static string Unquote(string value)
        {
            if (value == null)
                return "";
            return value.Trim().Trim('"').Trim();
        }

        private void PopulateDemoTree(string stamdefPath)
        {
            tvDemo.BeginUpdate();
            try
            {
                tvDemo.Nodes.Clear();
                string[] lines = File.ReadAllLines(stamdefPath);
                for (int i = 3; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0)
                        continue;

                    string[] fields = line.Split(';');
                    if (fields.Length < 7)
                        continue;

                    string level1 = Unquote(fields[1]);
                    string level2 = Unquote(fields[2]);
                    string level3 = Unquote(fields[6]);

                    if (level1.Length == 0)
                        continue;
                    if (level2.Length == 0)
                        continue;

                    TreeNode node1 = tvDemo.Nodes[level1];
                    if (node1 == null)
                        node1 = tvDemo.Nodes.Add(level1, level1);

                    TreeNode node2 = node1.Nodes[level2];
                    if (node2 == null)
                        node2 = node1.Nodes.Add(level2, level2);

                    if (level3.Length > 0 && node2.Nodes[level3] == null)
                        node2.Nodes.Add(level3, level3);
                }
            }
            finally
            {
                tvDemo.EndUpdate();
            }
        }

        private void treeView1_AfterSelect(object sender, TreeViewEventArgs e)
        {

        }

        private void btnGFKStats_Click(object sender, EventArgs e)
        {
            Cursor previousCursor = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                List<string> pinasFiles = new List<string>();
                foreach (object item in listFiles.Items)
                {
                    string fileName = item.ToString();
                    if (fileName.StartsWith("PINAS", StringComparison.OrdinalIgnoreCase))
                        pinasFiles.Add(Path.Combine(textGfkDir.Text, fileName));
                }

                string message = GFKBatchConverter.WriteStationsMissingFromGfkStats(pinasFiles);
                txtInfo.Text = message;
                MessageBox.Show(message);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
            finally
            {
                Cursor.Current = previousCursor;
            }
        }

        private static string NormalizePersonId(string value)
        {
            if (value == null)
                return "";
            return value.Trim().Replace("\"", "").PadLeft(10, '0');
        }

        private static Dictionary<string, int> LoadAgesFromStam(string stamFile)
        {
            Dictionary<string, int> agesByPerson = new Dictionary<string, int>();
            string[] lines = File.ReadAllLines(stamFile);
            if (lines.Length == 0)
                return agesByPerson;

            string[] headings = lines[0].Split(';');
            int ageColumn = -1;
            for (int h = 0; h < headings.Length; h++)
            {
                string heading = headings[h].Trim().Replace("\"", "");
                if (string.Equals(heading, "Age", StringComparison.OrdinalIgnoreCase))
                {
                    ageColumn = h;
                    break;
                }
            }
            if (ageColumn < 0)
                throw new InvalidDataException("Age column not found in STAM file: " + Path.GetFileName(stamFile));

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                    continue;

                string[] fields = line.Split(';');
                if (fields.Length <= ageColumn)
                    continue;

                string personId = NormalizePersonId(fields[0]);
                if (personId.Length == 0)
                    continue;

                int age;
                if (!int.TryParse(fields[ageColumn].Trim().Replace("\"", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out age))
                    continue;

                agesByPerson[personId] = age;
            }

            return agesByPerson;
        }

        private void btnUniverse_Click(object sender, EventArgs e)
        {
            List<DateTime> selectedDates = GetSelectedDates();
            if (selectedDates.Count != 1)
            {
                MessageBox.Show("Select a single date.");
                return;
            }

            DateTime date = selectedDates[0];
            List<string> filesForDate;
            if (!TryGetFilesToProcessForDate(textGfkDir.Text, date, out filesForDate))
            {
                MessageBox.Show("No files found for the selected date.");
                return;
            }

            string gewFile = null;
            string stamFile = null;
            foreach (string file in filesForDate)
            {
                string fileName = Path.GetFileName(file);
                if (gewFile == null && fileName.StartsWith("GEW", StringComparison.OrdinalIgnoreCase))
                    gewFile = file;
                else if (stamFile == null
                    && fileName.StartsWith("STAM", StringComparison.OrdinalIgnoreCase)
                    && !fileName.StartsWith("STAMDEF", StringComparison.OrdinalIgnoreCase))
                    stamFile = file;
            }

            if (gewFile == null || !File.Exists(gewFile))
            {
                MessageBox.Show("No GEW file found for the selected date.");
                return;
            }
            if (stamFile == null || !File.Exists(stamFile))
            {
                MessageBox.Show("No STAM file found for the selected date.");
                return;
            }

            try
            {
                Dictionary<string, int> agesByPerson = LoadAgesFromStam(stamFile);
                decimal totalWeight = 0m;
                decimal weight15Plus = 0m;
                decimal weight18Plus = 0m;
                string[] lines = File.ReadAllLines(gewFile);
                for (int i = 1; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0)
                        continue;

                    string[] fields = line.Split(';');
                    if (fields.Length < 3)
                        continue;

                    string weightText = fields[2].Trim().Replace("\"", "");
                    decimal weightValue;
                    if (!decimal.TryParse(weightText, NumberStyles.Number, CultureInfo.InvariantCulture, out weightValue))
                        continue;

                    totalWeight += weightValue;

                    string personId = NormalizePersonId(fields[1]);
                    int age;
                    if (!agesByPerson.TryGetValue(personId, out age))
                        continue;

                    if (age >= 15 && age < 100)
                        weight15Plus += weightValue;
                    if (age >= 18 && age < 100)
                        weight18Plus += weightValue;
                }

                MessageBox.Show(
                    "Total weight for " + date.ToString("dd-MM-yyyy") + ": " +
                    totalWeight.ToString(CultureInfo.InvariantCulture) +
                    Environment.NewLine +
                    "Weight 15+: " + weight15Plus.ToString(CultureInfo.InvariantCulture) +
                    Environment.NewLine +
                    "Weight 18+: " + weight18Plus.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
    }
}
