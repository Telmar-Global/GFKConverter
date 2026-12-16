using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using System.IO;
using static System.Collections.Specialized.BitVector32;

namespace GFKConverter
{
    public static class GFKBatchConverter
    {
        private static readonly string[] DateFormats = new string[]
        {
            "yyyy.MM.dd"
        };

        private static StreamWriter _logWriter;
        private static TextWriter _originalConsoleOut;

        private class ConsoleAndLogWriter : TextWriter
        {
            private readonly TextWriter _console;
            private readonly TextWriter _log;

            public ConsoleAndLogWriter(TextWriter console, TextWriter log)
            {
                _console = console;
                _log = log;
            }

            public override Encoding Encoding
            {
                get { return _console.Encoding; }
            }

            public override void Write(char value)
            {
                _console.Write(value);
                _log.Write(value);
            }

            public override void Write(string value)
            {
                _console.Write(value);
                _log.Write(value);
            }

            public override void WriteLine()
            {
                _console.WriteLine();
                _log.WriteLine();
            }

            public override void WriteLine(string value)
            {
                _console.WriteLine(value);
                _log.WriteLine(value);
            }
        }

        public static void OpenLog()
        {
            if (_logWriter != null)
                return;

            string logDirectory = Directory.GetCurrentDirectory() + "\\logs";
            if (!Directory.Exists(logDirectory))
                Directory.CreateDirectory(logDirectory);

            string logPath = logDirectory + "\\GfKConv-" + DateTime.Now.ToString("yyyyMMddHHmm") + ".log";
            _logWriter = new StreamWriter(logPath, true);
            _logWriter.AutoFlush = true;
            _originalConsoleOut = Console.Out;
            Console.SetOut(new ConsoleAndLogWriter(_originalConsoleOut, _logWriter));
        }

        public static void CloseLog()
        {
            if (_originalConsoleOut != null)
            {
                Console.SetOut(_originalConsoleOut);
                _originalConsoleOut = null;
            }

            if (_logWriter == null)
                return;

            _logWriter.Close();
            _logWriter = null;
        }

        private static void Report(string message, bool useGUI)
        {
            if (useGUI)
                MessageBox.Show(message);
            else
                Console.WriteLine(message);

            if (useGUI && _logWriter != null)
                _logWriter.WriteLine(message);
        }

        public static int Convertfiles(List<string> filestoProcess, bool useGUI, bool excludeStation0 = false)
        {
            bool closeLogOnExit = _logWriter == null;
            try
            {
                OpenLog();
                List<string> gewFiles = new List<string>();
                List<string> pinasFiles = new List<string>();
                List<string> stamFiles = new List<string>();
                string gfkDirectory = Properties.Settings.Default.GFKFileDirectory;
                string gffDirectory = Properties.Settings.Default.GFFDirectory;
                foreach (string file in filestoProcess)
                {
                    string fileName = Path.GetFileName(file);
                    string fullPath = Path.Combine(gfkDirectory, fileName);
                    if (fileName.StartsWith("GEW", StringComparison.OrdinalIgnoreCase))
                        gewFiles.Add(fullPath);
                    else if (fileName.StartsWith("PINAS", StringComparison.OrdinalIgnoreCase))
                        pinasFiles.Add(fullPath);
                    else if (fileName.StartsWith("STAM", StringComparison.OrdinalIgnoreCase)
                        && !fileName.StartsWith("STAMDEF", StringComparison.OrdinalIgnoreCase))
                        stamFiles.Add(fullPath);
                }

                if (gewFiles.Count == 0 && pinasFiles.Count == 0 && stamFiles.Count == 0)
                {
                    string msg = "No GEW, PINAS or STAM file found in the files to process.";
                    Report(msg, useGUI);
                    return -1;
                }

                HashSet<string> gewNumbers;
                string pinasValidationError = ValidatePinasfileForWeightsAndDemos(pinasFiles, gewFiles, stamFiles, out gewNumbers);
                if (pinasValidationError != null)
                {
                    Report(pinasValidationError, useGUI);
                    return -1;
                }

                if (gewFiles.Count > 0)
                    ConvertGFKWeights(gewFiles, gffDirectory);

                List<string> domesticids = new List<string>();
                if (stamFiles.Count > 0)
                    domesticids = ConvertGFKDemos(stamFiles, gffDirectory, gewNumbers);

                if (pinasFiles.Count > 0)
                    ConvertGFKViewing(pinasFiles, gffDirectory, domesticids, new HashSet<string>(), excludeStation0);

                string processedDirectory = Properties.Settings.Default.GFKProcessedDirectory;
                if (!Directory.Exists(processedDirectory))
                    Directory.CreateDirectory(processedDirectory);

                string movePrefix = DateTime.Now.ToString("yyyyMMdd_HHmmss_");
                foreach (string file in filestoProcess)
                {
                    string fileName = Path.GetFileName(file);
                    string sourcePath = File.Exists(file) ? file : Path.Combine(gfkDirectory, fileName);
                    string destPath = Path.Combine(processedDirectory, movePrefix + fileName);
                    File.Move(sourcePath, destPath);
                }

                Report("Processing complete", useGUI);
                return 0;
            }
            catch (Exception ex)
            {
                Report("An unexpected error occurred: " + ex.ToString(), useGUI);
                return -2;
            }
            finally
            {
                if (closeLogOnExit)
                    CloseLog();
            }
        }

        private static string ValidatePinasfileForWeightsAndDemos(List<string> pinasFiles, List<string> gewFiles, List<string> stamFiles, out HashSet<string> gewNumbers)
        {
            gewNumbers = new HashSet<string>();

            Dictionary<DateTime, HashSet<string>> gewIdsByDate = LoadNormalizedIdsByDate(gewFiles, 1);
            Dictionary<DateTime, HashSet<string>> stamIdsByDate = LoadNormalizedIdsByDate(stamFiles, 0);

            foreach (KeyValuePair<DateTime, HashSet<string>> gewEntry in gewIdsByDate)
            {
                foreach (string id in gewEntry.Value)
                    gewNumbers.Add(id);
            }

            if (pinasFiles.Count == 0)
                return null;

            foreach (string pinasFile in pinasFiles)
            {
                DateTime fileDate;
                if (!TryParseJulianFileDate(pinasFile, out fileDate))
                    continue;

                HashSet<string> gewIds;
                if (!gewIdsByDate.TryGetValue(fileDate.Date, out gewIds))
                    gewIds = new HashSet<string>();

                HashSet<string> stamIds;
                if (!stamIdsByDate.TryGetValue(fileDate.Date, out stamIds))
                    stamIds = new HashSet<string>();

                List<string> personIds = ReadUniquePersonIds(pinasFile);
                string pinasFileName = Path.GetFileName(pinasFile);
                foreach (string personId in personIds)
                {
                    if (!gewIds.Contains(personId))
                        return "For the file " + pinasFileName + "  the respondent " + personId + " has no weight defined in the GEW file.";
                    if (!stamIds.Contains(personId))
                        return "For the file " + pinasFileName + "  the respondent " + personId + " has no demographic defined in the STAM file.";
                }
            }

            return null;
        }

        private static List<string> ReadUniquePersonIds(string pinasFile)
        {
            int personIdColumn = 4;
            if (File.Exists(pinasFile))
            {
                string[] lines = File.ReadAllLines(pinasFile);
                if (lines.Length > 0)
                {
                    string[] headings = lines[0].Split(';');
                    int headingColumn = FindHeadingColumn(headings, "Person-ID");
                    if (headingColumn >= 0)
                        personIdColumn = headingColumn;
                }
            }

            return ReadUniqueViewerNumbers(pinasFile, personIdColumn);
        }

        private static Dictionary<DateTime, HashSet<string>> LoadNormalizedIdsByDate(List<string> files, int columnIndex)
        {
            Dictionary<DateTime, HashSet<string>> idsByDate = new Dictionary<DateTime, HashSet<string>>();
            foreach (string file in files)
            {
                DateTime fileDate;
                if (!TryParseJulianFileDate(file, out fileDate))
                    continue;

                DateTime key = fileDate.Date;
                HashSet<string> ids;
                if (!idsByDate.TryGetValue(key, out ids))
                {
                    ids = new HashSet<string>();
                    idsByDate.Add(key, ids);
                }
                AddNormalizedIdsFromColumn(file, columnIndex, ids);
            }
            return idsByDate;
        }

        private static List<string> ReadUniqueViewerNumbers(string filePath, int columnIndex)
        {
            List<string> uniqueIds = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            AddNormalizedIdsFromColumn(filePath, columnIndex, seen, uniqueIds);
            return uniqueIds;
        }

        private static void AddNormalizedIdsFromColumn(string filePath, int columnIndex, HashSet<string> ids)
        {
            AddNormalizedIdsFromColumn(filePath, columnIndex, ids, null);
        }

        private static void AddNormalizedIdsFromColumn(string filePath, int columnIndex, HashSet<string> ids, List<string> orderedIds)
        {
            if (!File.Exists(filePath))
                return;

            string[] lines = File.ReadAllLines(filePath);
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                    continue;

                string[] fields = line.Split(';');
                if (fields.Length <= columnIndex)
                    continue;

                string id = fields[columnIndex].Trim().Replace("\"", "");
                if (id.Length == 0)
                    continue;

                id = id.PadLeft(10, '0');
                if (ids.Add(id) && orderedIds != null)
                    orderedIds.Add(id);
            }
        }

        private static void ConvertGFKWeights(List<string> gewFiles, string gffDirectory)
        {
            foreach (string gewFile in gewFiles)
            {
                Console.WriteLine("Converting " + Path.GetFileName(gewFile));
                DateTime fileDate = ParseJulianFileDate(gewFile);
                string outputPath = Path.Combine(gffDirectory, "W" + fileDate.ToString("yyyyMMdd") + ".DAT");
                using (StreamWriter sw = new StreamWriter(outputPath))
                {
                    string[] lines = File.ReadAllLines(gewFile);
                    for (int i = 1; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0)
                            continue;

                        string[] fields = line.Split(';');
                        if (fields.Length < 3)
                            continue;

                        DateTime date = ParseDate(fields[0].Trim());
                        string person = fields[1].Trim();
                        person = person.Replace("\"", "").PadLeft(10, '0');
                        string weight = fields[2].Trim().Replace("\"", "");
                        decimal weightValue = decimal.Parse(weight, NumberStyles.Number, CultureInfo.InvariantCulture);
                        weight = decimal.Truncate(weightValue * 10000m).ToString("0", CultureInfo.InvariantCulture);
                        weight = weight.PadLeft(10, '0');
                        sw.WriteLine(date.ToString("yyyyMMdd") + person + "00100000" + weight);
                    }
                }
            }
        }

        private static void ConvertGFKViewing(List<string> pinasFiles, string gffDirectory, List<string> domesticids, HashSet<string> missingGewViewers, bool excludeStation0)
        {
            Dictionary<int, string> stationMap = ReadStationMap();
            HashSet<int> ignoredStations = ReadIgnoredStations();
            foreach (string pinasFile in pinasFiles)
            {
                Console.WriteLine("Converting " + Path.GetFileName(pinasFile));
                DateTime fileDate = ParseJulianFileDate(pinasFile);
                string outputPath = Path.Combine(gffDirectory, "V" + fileDate.ToString("yyyyMMdd") + ".DAT");
                string statoutputPath = Path.Combine(gffDirectory, "stn" + fileDate.ToString("yyyyMMdd") + ".DAT");
                Dictionary<string, string> uniqueStations = new Dictionary<string, string>();
                using (StreamWriter sw = new StreamWriter(outputPath))
                {
                    string[] lines = File.ReadAllLines(pinasFile);
                    if (lines.Length == 0)
                        continue;

                    string[] headings = lines[0].Split(';');
                    int personIdColumn = FindHeadingColumn(headings, "Person-ID");
                    int guestViewingColumn = FindHeadingColumn(headings, "Guest Viewing");
                    int vodPlatformColumn = FindHeadingColumn(headings, "Streaming Platform");
                    int sourceMediaColumn = FindHeadingColumn(headings, "Source Media");
                    int playBackDateColumn = FindHeadingColumn(headings, "Playback date in format yyyy.mm.dd");
                    int stationIdColumn = FindHeadingColumn(headings, "Station ID");
                    int stationColumn = FindHeadingColumn(headings, "Station");
                    int starttimeColumn = FindHeadingColumn(headings, "Starttime of broadcast/interval");
                    int durationColumn = FindHeadingColumn(headings, "Viewing duration in seconds");
                    if (personIdColumn < 0)
                        throw new Exception("Column \"Person-ID\" was not found in " + pinasFile);
                    if (guestViewingColumn < 0)
                        throw new Exception("Column \"Guest Viewing\" was not found in " + pinasFile);
                    if (vodPlatformColumn < 0)
                        throw new Exception("Column \"Streaming Platform\" was not found in " + pinasFile);
                    if (sourceMediaColumn < 0)
                        throw new Exception("Column \"Source Media\" was not found in " + pinasFile);
                    if (playBackDateColumn < 0)
                        throw new Exception("Column \"Playback date in format yyyy.mm.dd\" was not found in " + pinasFile);
                    if (stationIdColumn < 0)
                        throw new Exception("Column \"Station ID\" was not found in " + pinasFile);
                    if (stationColumn < 0)
                        throw new Exception("Column \"Station\" was not found in " + pinasFile);
                    if (starttimeColumn < 0)
                        throw new Exception("Column \"Starttime of broadcast/interval\" was not found in " + pinasFile);
                    if (durationColumn < 0)
                        throw new Exception("Column \"Viewing duration in seconds\" was not found in " + pinasFile);

                    for (int i = 1; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0)
                            continue;

                        string[] fields = line.Split(';');
                        if (fields.Length < 1)
                            continue;

                        DateTime progdate = ParseDate(fields[1].Trim());
                        DateTime usagedate = ParseDate(fields[2].Trim());
                        bool hasplaybackdate = (fields[playBackDateColumn].Trim() != "");
                        if (hasplaybackdate)
                        {
                            usagedate = ParseDate(fields[playBackDateColumn].Trim());
                        }

                        string HHID = fields[personIdColumn].Trim().Replace("\"", "").PadLeft(10, '0');
                        if (missingGewViewers.Contains(HHID))
                            continue;

                        string stationRaw = fields[stationIdColumn].Trim().Replace("\"", "");

                        //Station 0 will now be in GFK Ignore;
                        int stationRawValue;
                        if (int.TryParse(stationRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out stationRawValue)
                            && (ignoredStations.Contains(stationRawValue)))
                            continue;

                        // Default to the PINAS station; only replace it when GFKStats has a mapping.
                        string station = ToFourDigitStation(stationRaw);
                        string mappedStation;
                        int mappedStationValue;
                        if (int.TryParse(stationRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out stationRawValue)
                            && stationMap.TryGetValue(stationRawValue, out mappedStation)
                            && int.TryParse(mappedStation, NumberStyles.Integer, CultureInfo.InvariantCulture, out mappedStationValue))
                        {
                            station = ToFourDigitStation(mappedStationValue);
                        }

                        string stnname = fields.Length > stationColumn ? fields[stationColumn].Trim().Replace("\"", "") : "";
                        if (!uniqueStations.ContainsKey(station))
                            uniqueStations.Add(station, stnname);

                        string starttime = fields[starttimeColumn].Trim().Replace("\"", "").PadLeft(8, '0');
                        if (starttime.StartsWith("00"))
                            starttime = "24" + starttime.Substring(2);
                        else if (starttime.StartsWith("01"))
                            starttime = "25" + starttime.Substring(2);
                        starttime = starttime.Replace(":", "");
                        string duration = fields[durationColumn].Trim().Replace("\"", "").PadLeft(5, '0');
                        string outofhome = fields[guestViewingColumn].Trim().Replace("\"", "");
                        string vodPlatform = fields[vodPlatformColumn].Trim().Replace("\"", "");
                        string sourceMedia = fields[sourceMediaColumn].Trim().Replace("\"", "");
                        //Now some logic about the flags
                        char[] TSVflags = "0000".ToCharArray();
                        char[] viewflags = "0000000000000000".ToCharArray();
                        // Flag 1 - Normal viewing on Broadcast station
                        viewflags[0] = '0';
                        // Flag 2 - Set if Guest
                        if (outofhome != "0")
                        {
                            viewflags[1] = '1';
                        }
                        // Flag 3 - Set if Domestic worker
                        if (domesticids.Contains(HHID))
                        {
                            viewflags[2] = '1';
                        }
                        //Flag 14 must be set if sourceMedia = 2
                        if (sourceMedia == "2")
                        {
                            viewflags[13] = '1';
                        }
                        // Time shifted viewing is when the record has a playback date.
                        // Flag 4 - Set for normal viewing playbackdate = date
                        if (hasplaybackdate)
                        {
                            TimeSpan difference = usagedate - progdate;
                            int totalDays = (int)difference.TotalDays + 1;
                            string dayDigits = totalDays.ToString("00");
                            TSVflags[0] = dayDigits[0];
                            TSVflags[1] = dayDigits[1];
                            // Viewed on same day as aired
                            if (fields[1] == fields[2]) 
                            {
                                viewflags[3] = '1';
                            }
                            else
                            {
                                // Flag 5 - Normal viewing + 1 = (( Playbackdate - Date ) <= 7 )
                                if (totalDays <= 7)
                                {
                                    viewflags[4] = '1';
                                }

                                // Flag 6 - Normal viewing + 8 = (( Playbackdate - Date ) <= 27 )
                                if ((totalDays > 7) && (totalDays <= 27))
                                {
                                    viewflags[5] = '1';
                                }
                            }
                        }
                        string flags = new string(viewflags);
                        string tsvFlags = new string(TSVflags);
                        int vodPlatformValue;
                        bool writeTotal = false;
                        if (int.TryParse(vodPlatform, NumberStyles.Integer, CultureInfo.InvariantCulture, out vodPlatformValue)
                            && vodPlatformValue == 0)
                        {
                            writeTotal = true;
                            viewflags[12] = '0';
                            viewflags[13] = '0';
                            flags = new string(viewflags);
                         }
                        else
                        {
                            if (vodPlatformValue == stationRawValue) 
                            {
                                viewflags[12] = '1';
                                flags = new string(viewflags);
                            }
                            else
                            {
                                viewflags[12] = '0';
                                flags = new string(viewflags);
                                writeTotal = true;
                            }
                        }
                        sw.WriteLine(progdate.ToString("yyyyMMdd" + HHID + "001" + station + starttime + duration + tsvFlags + flags));
                        if (writeTotal)
                        {
                        //    sw.WriteLine(progdate.ToString("yyyyMMdd" + HHID + "001" + "0000" + starttime + duration + tsvFlags + flags));
                        }

                        // And one more for total viewing Station 0
                        // Flag 13 - Set if VOD-Platform is greater than 0
                        // and equals the original station from the file (not the mapped station).
                        // but only for the total line.
                        //if (int.TryParse(vodPlatform, NumberStyles.Integer, CultureInfo.InvariantCulture, out vodPlatformValue)
                        //    && vodPlatformValue > 0
                        //    && vodPlatformValue == stationRawValue)
                        //{
                        //    viewflags[12] = '1';
                        //    flags = new string(viewflags);
                        //}
                        
                        
                    }
                }

                using (StreamWriter stnsw = new StreamWriter(statoutputPath))
                {
                    foreach (KeyValuePair<string, string> pair in uniqueStations)
                    {
                        string stn = pair.Key.TrimStart('0');
                        if (stn.Length == 0)
                            stn = "0";
                        string stnname = pair.Value;
                        stnsw.WriteLine("{0}\t{1}", stn, stnname + " " + stn.ToString());
                    }
                }
            }
        }

        private static int FindHeadingColumn(string[] headings, string headingName)
        {
            for (int i = 0; i < headings.Length; i++)
            {
                string heading = headings[i].Trim().Replace("\"", "");
                if (string.Equals(heading, headingName, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        private class DemoControlInfo
        {
            public string Title;
            public int FlagPosition;
            public int FlagPadding;
            public DateTime StartDate;
            public DateTime EndDate;
        }

        private static List<string> ConvertGFKDemos(List<string> stamFiles, string gffDirectory, HashSet<string> gewNumbers)
        {
            List<string> domesticids = new List<string>();
            HashSet<DemoControlInfo> DemoControl = ReadDemoControl();
            HashSet<string> missingHeadings = new HashSet<string>();
            HashSet<string> reportedMissingFromStam = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string stamFile in stamFiles)
            {
                Console.WriteLine("Converting " + Path.GetFileName(stamFile));
                int domesticRef = ReadDomesticWorkerRef(stamFile);
                DateTime fileDate = ParseJulianFileDate(stamFile);
                string[] lines = File.ReadAllLines(stamFile);
                if (lines.Length == 0)
                    continue;

                string outputPath = Path.Combine(gffDirectory, "D" + fileDate.ToString("yyyyMMdd") + ".DAT");
                HashSet<string> stamHeadings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (StreamWriter sw = new StreamWriter(outputPath))
                {

                    List<string> DemoHeadings = new List<string>();
                    string[] headingFields = lines[0].Split(';');
                    foreach (string headingField in headingFields)
                        DemoHeadings.Add(headingField.Trim().Replace("\"", ""));

                    for (int h = 1; h < DemoHeadings.Count; h++)
                    {
                        string stamHeading = DemoHeadings[h];
                        if (stamHeading.Length > 31)
                            stamHeading = stamHeading.Substring(0, 31);
                        stamHeading = stamHeading.Trim();
                        if (stamHeading.Length > 0)
                            stamHeadings.Add(stamHeading);
                    }

                    for (int i = 1; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0)
                            continue;

                        string[] fields = line.Split(';');
                        if (fields.Length < 1)
                            continue;

                        string firstItem = fields[0].Trim().Replace("\"", "").PadLeft(10, '0');
                        if (!gewNumbers.Contains(firstItem))
                            continue;

                        if (fields.Length >= 23)
                        {
                            string column23 = fields[23].Trim().Replace("\"", "").Trim();
                            int column23Value;
                            if (int.TryParse(column23, NumberStyles.Integer, CultureInfo.InvariantCulture, out column23Value)
                                && column23Value == domesticRef)
                            {
                                domesticids.Add(firstItem);
                            }
                        }

                        StringBuilder outputLine = new StringBuilder(fileDate.ToString("yyyyMMdd") + firstItem + "001");
                        for (int f = 1; f < fields.Length; f++)
                        {
                            string heading = f < DemoHeadings.Count ? DemoHeadings[f] : "";
                            if (heading.Length > 31)
                                heading = heading.Substring(0, 31);
                            heading = heading.Trim();

                            DemoControlInfo demoInfo = FindDemoControl(DemoControl, heading);
                            if (demoInfo == null)
                            {
                                if (missingHeadings.Add(heading))
                                    Console.WriteLine("Demographic " + heading + " is not defined in democontrol.dat");
                                continue;
                            }

                            string item = fields[f].Trim().Replace("\"", "");
                            if (string.Equals(heading, "Age", StringComparison.OrdinalIgnoreCase))
                            {
                                int age;
                                if (int.TryParse(item, NumberStyles.Integer, CultureInfo.InvariantCulture, out age) && age > 99)
                                    item = "99";
                            }
                            else if (string.Equals(heading, "Part of Universe", StringComparison.OrdinalIgnoreCase))
                            {
                                // Split keeps a space between delimiters as " "; Trim then makes it "".
                                // PlaceFlag would pad that to 0 — map blank/space to 2 instead.
                                if (string.IsNullOrWhiteSpace(item))
                                    item = "2";
                            }
                            PlaceFlag(outputLine, demoInfo.FlagPosition, demoInfo.FlagPadding, item);
                        }

                        sw.WriteLine(outputLine.ToString());
                    }
                }

                List<string> missingFromStam = new List<string>();
                foreach (DemoControlInfo info in DemoControl)
                {
                    if (fileDate.Date < info.StartDate.Date || fileDate.Date > info.EndDate.Date)
                        continue;
                    if (!stamHeadings.Contains(info.Title) && reportedMissingFromStam.Add(info.Title))
                        missingFromStam.Add(info.Title);
                }
                missingFromStam.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string title in missingFromStam)
                    Console.WriteLine("Demographic " + title + " is defined in democontrol.dat but not in the STAM file");
            }
            return domesticids;
        }

        public static string WriteStationsMissingFromGfkStats(IEnumerable<string> pinasFiles)
        {
            Dictionary<int, string> stationMap = ReadStationMap();
            Dictionary<int, string> missingStations = new Dictionary<int, string>();

            foreach (string pinasFile in pinasFiles)
            {
                if (!File.Exists(pinasFile))
                    continue;

                string[] lines = File.ReadAllLines(pinasFile);
                if (lines.Length == 0)
                    continue;

                string[] headings = lines[0].Split(';');
                int stationIdColumn = FindHeadingColumn(headings, "Station ID");
                int stationColumn = FindHeadingColumn(headings, "Station");
                if (stationIdColumn < 0 || stationColumn < 0)
                    continue;

                for (int i = 1; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0)
                        continue;

                    string[] fields = line.Split(';');
                    if (fields.Length <= stationIdColumn || fields.Length <= stationColumn)
                        continue;

                    string stationRaw = fields[stationIdColumn].Trim().Replace("\"", "");
                    int stationRawValue;
                    if (!int.TryParse(stationRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out stationRawValue))
                        continue;

                    if (stationMap.ContainsKey(stationRawValue))
                        continue;

                    string stationName = fields[stationColumn].Trim().Replace("\"", "");
                    string existingName;
                    if (!missingStations.TryGetValue(stationRawValue, out existingName) || existingName.Length == 0)
                        missingStations[stationRawValue] = stationName;
                }
            }

            string logPath = GetLogPath();
            bool onlyStationZero = missingStations.Count == 1 && missingStations.ContainsKey(0);
            if (missingStations.Count == 0 || onlyStationZero)
            {
                if (File.Exists(logPath))
                    File.Delete(logPath);

                if (onlyStationZero)
                    return "Only station 0 is missing from GFKStats. GFKStats.log was not written.";
                return "No PINAS stations are missing from GFKStats. GFKStats.log was not written.";
            }

            EnsureLogDirectory();

            List<int> stations = new List<int>(missingStations.Keys);
            stations.Sort();
            using (StreamWriter sw = new StreamWriter(logPath))
            {
                foreach (int station in stations)
                    sw.WriteLine(station.ToString(CultureInfo.InvariantCulture) + " - " + missingStations[station]);
            }

            return "Wrote " + stations.Count + " station(s) to " + logPath;
        }

        private static string GetLogPath()
        {
            return Path.Combine(Directory.GetCurrentDirectory(), "logs", "GFKStats.log");
        }

        private static void EnsureLogDirectory()
        {
            string logDirectory = Path.Combine(Directory.GetCurrentDirectory(), "logs");
            if (!Directory.Exists(logDirectory))
                Directory.CreateDirectory(logDirectory);
        }

        private static string ToFourDigitStation(int stationNumber)
        {
            int normalized = stationNumber % 10000;
            if (normalized < 0)
                normalized += 10000;
            return normalized.ToString("0000", CultureInfo.InvariantCulture);
        }

        private static string ToFourDigitStation(string stationText)
        {
            int stationNumber;
            if (int.TryParse(stationText, NumberStyles.Integer, CultureInfo.InvariantCulture, out stationNumber))
                return ToFourDigitStation(stationNumber);

            string station = stationText == null ? "" : stationText.Trim();
            if (station.Length > 4)
                station = station.Substring(station.Length - 4);
            return station.PadLeft(4, '0');
        }

        private static Dictionary<int, string> ReadStationMap()
        {
            Dictionary<int, string> stationMap = new Dictionary<int, string>();
            string path = Path.Combine(Properties.Settings.Default.MapFiles, "gfkstats.txt");
            if (!File.Exists(path))
                throw new FileNotFoundException("gfkstats.txt file not found in directory " + Properties.Settings.Default.MapFiles);

            string[] lines = File.ReadAllLines(path);
            foreach (string strline in lines)
            {
                string line = strline.Trim();
                if (line.Length == 0)
                    continue;

                string[] fields = line.Split(';');
                if (fields.Length < 2)
                    continue;

                int gfkStation;
                if (!int.TryParse(fields[0].Trim().Replace("\"", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out gfkStation))
                    continue;

                string telmarStation = fields[1].Trim().Replace("\"", "").PadLeft(4, '0');
                if (telmarStation.Length > 4)
                    telmarStation = telmarStation.Substring(telmarStation.Length - 4);
                stationMap[gfkStation] = telmarStation;
            }
            return stationMap;
        }

        private static HashSet<int> ReadIgnoredStations()
        {
            HashSet<int> ignoredStations = new HashSet<int>();
            string path = Path.Combine(Properties.Settings.Default.MapFiles, "GFKIgnore.TXT");
            if (!File.Exists(path))
                throw new FileNotFoundException("GFKIgnore.TXT file not found in directory " + Properties.Settings.Default.MapFiles);

            string[] lines = File.ReadAllLines(path);
            foreach (string strline in lines)
            {
                string line = strline.Trim();
                if (line.Length == 0)
                    continue;

                string[] fields = line.Split(';');
                if (fields.Length < 1)
                    continue;

                int stationNumber;
                if (!int.TryParse(fields[0].Trim().Replace("\"", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out stationNumber))
                    continue;

                ignoredStations.Add(stationNumber);
            }
            return ignoredStations;
        }

        private static HashSet<DemoControlInfo> ReadDemoControl()
        {
            HashSet<DemoControlInfo> demoControl = new HashSet<DemoControlInfo>();
            string path = Path.Combine(Properties.Settings.Default.GFFDirectory, "DEMOCONTROL.DAT");
            if (!File.Exists(path))
                throw new FileNotFoundException("DEMOCONTROL.DAT file not found in directory " + Properties.Settings.Default.GFFDirectory);

            string[] lines = File.ReadAllLines(path);
            foreach (string strline in lines)
            {
                if (strline.Length < 46)
                    continue;

                DemoControlInfo info = new DemoControlInfo();
                info.Title = strline.Substring(8, 31).Trim();
                info.FlagPosition = int.Parse(strline.Substring(40, 4).Trim());
                info.FlagPadding = int.Parse(strline.Substring(44, 2).Trim());
                if (strline.Length >= 63)
                {
                    info.StartDate = ParseYyyyMmDd(strline.Substring(47, 8));
                    info.EndDate = ParseYyyyMmDd(strline.Substring(55, 8));
                }
                if (info.Title.Length > 0)
                    demoControl.Add(info);
            }
            return demoControl;
        }

        private static DateTime ParseYyyyMmDd(string value)
        {
            DateTime date;
            value = value.Trim();
            if (!DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                throw new FormatException("Invalid YYYYMMDD date in democontrol.dat: " + value);
            return date;
        }

        private static DemoControlInfo FindDemoControl(HashSet<DemoControlInfo> demoControl, string title)
        {
            foreach (DemoControlInfo info in demoControl)
            {
                if (string.Equals(info.Title, title, StringComparison.OrdinalIgnoreCase))
                    return info;
            }
            return null;
        }

        private static void PlaceFlag(StringBuilder sb, int flagPosition, int flagPadding, string value)
        {
            int start = flagPosition - 1;
            if (start < 0)
                start = 0;
            string padded = value.PadLeft(flagPadding, '0');
            if (padded.Length > flagPadding)
                padded = padded.Substring(padded.Length - flagPadding);

            while (sb.Length < start + flagPadding)
                sb.Append('0');
            for (int i = 0; i < flagPadding; i++)
                sb[start + i] = padded[i];
        }

        private static int ReadDomesticWorkerRef(string stamFile)
        {
            string directory = Path.GetDirectoryName(stamFile);
            string fileName = Path.GetFileName(stamFile);
            string stamdefFileName;
            if (fileName.StartsWith("STAMDEF", StringComparison.OrdinalIgnoreCase))
            {
                stamdefFileName = fileName;
            }
            else
            {
                int stamIndex = fileName.IndexOf("STAM", StringComparison.OrdinalIgnoreCase);
                if (stamIndex < 0)
                    throw new FormatException("STAM file name does not contain STAM: " + fileName);
                stamdefFileName = fileName.Substring(0, stamIndex) + "STAMDEF" + fileName.Substring(stamIndex + 4);
            }
            string stamdefPath = Path.Combine(directory, stamdefFileName);
            if (!File.Exists(stamdefPath))
                throw new FileNotFoundException("STAMDEF file not found: " + stamdefPath);

            string[] lines = File.ReadAllLines(stamdefPath);
            foreach (string strline in lines)
            {
                string line = strline.Trim();
                if (line.Length == 0)
                    continue;

                string[] fields = line.Split(';');
                if (fields.Length < 7)
                    continue;

                string column7 = fields[6].Trim().Replace("\"", "").Trim();
                if (column7.IndexOf("Domestic worker", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                string column6 = fields[5].Trim().Replace("\"", "").Trim();
                int domesticRef;
                if (!int.TryParse(column6, NumberStyles.Integer, CultureInfo.InvariantCulture, out domesticRef))
                    throw new FormatException("Invalid Domestic worker value in STAMDEF file: " + column6);
                return domesticRef;
            }

            throw new InvalidDataException("Domestic worker not found in STAMDEF file: " + stamdefPath);
        }

        public static bool TryParseJulianFileDate(string filePath, out DateTime fileDate)
        {
            fileDate = DateTime.MinValue;
            if (string.IsNullOrEmpty(filePath))
                return false;

            string fileName = Path.GetFileName(filePath);
            string nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
            string extension = Path.GetExtension(fileName).TrimStart('.');
            if (nameWithoutExt.Length >= 3)
            {
                int julianDay;
                int year;
                if (int.TryParse(nameWithoutExt.Substring(nameWithoutExt.Length - 3), out julianDay)
                    && int.TryParse(extension, out year))
                {
                    if (year < 100)
                        year += (year < 50) ? 2000 : 1900;
                    try
                    {
                        fileDate = new DateTime(year, 1, 1).AddDays(julianDay - 1);
                        if (fileDate.Year == year)
                            return true;
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                    }
                }
            }
            fileDate = DateTime.MinValue;
            return false;
        }

        private static DateTime ParseJulianFileDate(string filePath)
        {
            DateTime fileDate;
            if (TryParseJulianFileDate(filePath, out fileDate))
                return fileDate;
            throw new FormatException("Invalid Julian date in file name: " + Path.GetFileName(filePath));
        }

        private static DateTime ParseDate(string value)
        {
            DateTime date;
            value = value.Trim().Trim('"').Trim();
            if (DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                return date;
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                return date;
            if (DateTime.TryParse(value, new CultureInfo("nl-NL"), DateTimeStyles.None, out date))
                return date;
            throw new FormatException("Invalid date: " + value);
        }
    }
}
