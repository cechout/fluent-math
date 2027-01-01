using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using FluentMath.Models;
using FluentMath.Persistence.Models;

namespace FluentMath.Persistence.Services
{
    // the persistence service:
    // the disk layer under every saved state, one json file per area
    //
    // - load: a missing or broken file gives the defaults
    // - save: debounced per file; the rates are written at once
    // - locked file: waited for briefly; one that could not be read is not overwritten in this run
    // - quarantine: a file that does not parse is moved aside
    // - backup: exports and imports the files as one zip
    // - reset: deletes the files of one group
    //
    // callers hand in plain data and get plain data back, and the root folder is handed in,
    // so the tests run the service without the app
    public class PersistenceService
    {
        // === fields ===

        // --- files ---
        public const string SettingsFileName = "settings.json";
        public const string WindowStateFileName = "window-state.json";
        public const string PageStateFileName = "page-state.json";
        public const string HistoryFileName = "history.json";
        public const string RatesFileName = "rates.json";

        // --- quarantine ---
        // a file that does not parse is moved into the quarantine folder;
        // it is kept there for a while, in case a problem gets reported
        private const string QuarantineFolderName = "quarantine";
        private const string CorruptSuffix = ".corrupt-";
        private static readonly TimeSpan QuarantineRetention = TimeSpan.FromDays(30);

        // a save waits until no further change came for this long,
        // so rapid changes (a window drag above all) are written once
        private const int DebounceMs = 1000;

        // a file another program holds open (a backup, a virus scanner) is tried again for a moment:
        // 5 attempts, 100 ms apart → 400 ms at most
        // (first cut)
        private const int FileAttempts = 5;
        private const int FileRetryMs = 100;

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly string _rootFolder;
        private readonly PendingFile _settings;
        private readonly PendingFile _windowStates;
        private readonly PendingFile _pageState;
        private readonly PendingFile _history;
        private readonly string _ratesPath; // a path alone, since the rates have no debounce (see SaveRates)

        // held while a json is handed over and while a file is written;
        // the debounce timers fire on the thread pool, beside the ui thread
        private readonly object _gate = new object();

        // a reset or an import has changed the files, and a restart follows; every later save is refused
        // (what the app still holds in memory is older than the files by then)
        private bool _isSuspended;


        // === singleton instance ===

        // the service of the app; App initializes it once at launch with the folder of this build (see AppDataFolder)
        public static PersistenceService Instance { get; private set; } = null!;

        public static void Initialize(string rootFolder)
        {
            Instance = new PersistenceService(rootFolder);
        }


        // === constructor ===

        public PersistenceService(string rootFolder)
        {
            _rootFolder = rootFolder;
            _settings = new PendingFile(Path.Combine(rootFolder, SettingsFileName));
            _windowStates = new PendingFile(Path.Combine(rootFolder, WindowStateFileName));
            _pageState = new PendingFile(Path.Combine(rootFolder, PageStateFileName));
            _history = new PendingFile(Path.Combine(rootFolder, HistoryFileName));
            _ratesPath = Path.Combine(rootFolder, RatesFileName);

            TidyQuarantine();
        }


        // === public api ===

        public string RootFolder => _rootFolder;

        // --- load ---
        // a missing or broken file gives the defaults
        public AppSettingsData LoadSettings() => LoadFile<AppSettingsData>(_settings) ?? new AppSettingsData();
        public Dictionary<string, WindowState> LoadWindowStates() => LoadFile<Dictionary<string, WindowState>>(_windowStates) ?? new Dictionary<string, WindowState>();
        public PageStateData LoadPageState() => LoadFile<PageStateData>(_pageState) ?? new PageStateData();
        public HistoryData LoadHistory() => LoadFile<HistoryData>(_history) ?? new HistoryData();

        // --- debounced save ---
        // the data is serialized at once, so a later change to the data cannot reach this write
        public void SaveSettingsDebounced(AppSettingsData data) => QueueSave(_settings, data);
        public void SaveWindowStatesDebounced(Dictionary<string, WindowState> data) => QueueSave(_windowStates, data);
        public void SavePageStateDebounced(PageStateData data) => QueueSave(_pageState, data);
        public void SaveHistoryDebounced(HistoryData data) => QueueSave(_history, data);

        // writes every pending save at once
        // (on exit and after a crash the timers would never get to fire)
        public void FlushAll()
        {
            Flush(_settings);
            Flush(_windowStates);
            Flush(_pageState);
            Flush(_history);
        }

        // --- rates ---
        // the last ECB rates, for when the feed cannot be reached;
        // they are a cache and no setting, so no backup holds them and no reset deletes them

        // the saved rates; null without a file or with an empty table
        public RateTable? LoadRates()
        {
            RateTable? rates = LoadFile<RateTable>(_ratesPath, out _);
            return rates?.Rates?.Count > 0 ? rates : null;
        }

        // writes the rates at once; each fetch saves only once, so there is nothing to debounce
        public void SaveRates(RateTable rates)
        {
            string json = JsonSerializer.Serialize(rates, JsonOptions);

            lock (_gate)
            {
                if (_isSuspended) return;

                WriteFile(_ratesPath, json);
            }
        }

        // --- reset ---
        // deletes the files of one group, so the restart that follows brings the group back on its defaults
        // (the caller restarts the app)
        public void ResetSettings() => Reset(_settings);
        public void ResetWindowAndPageStates() => Reset(_windowStates, _pageState);
        public void ResetHistory() => Reset(_history);
        public void ResetAll() => Reset(_settings, _windowStates, _pageState, _history);

        // --- backup ---

        // writes every file into one zip;
        // a file that was never written is left out, and an import brings its area back on the defaults
        //
        // flushes first, so the zip holds the state of this moment
        public void ExportBackup(string zipPath)
        {
            FlushAll();

            if (File.Exists(zipPath)) File.Delete(zipPath);

            using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            foreach (PendingFile file in AllFiles)
            {
                if (File.Exists(file.Path)) zip.CreateEntryFromFile(file.Path, Path.GetFileName(file.Path));
            }
        }

        // writes the files of a backup over the current files;
        // false for a zip that is no valid backup, and then no file is touched
        // (the caller restarts the app)
        // - every entry has to be one of the files and to load as its type, before any file is touched
        // - a file the backup lacks is deleted, since an export leaves out only a file that was never written
        public bool ImportBackup(string zipPath)
        {
            try
            {
                var contents = new Dictionary<PendingFile, string>();

                using (ZipArchive zip = ZipFile.OpenRead(zipPath))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        PendingFile? file = Array.Find(AllFiles, f => Path.GetFileName(f.Path) == entry.FullName);
                        if (file == null || contents.ContainsKey(file)) return false;

                        using var reader = new StreamReader(entry.Open());
                        string json = reader.ReadToEnd();
                        if (!Parses(file, json)) return false;

                        contents[file] = json;
                    }
                }

                lock (_gate)
                {
                    Suspend();

                    foreach (PendingFile file in AllFiles)
                    {
                        if (contents.TryGetValue(file, out string? json)) WriteFile(file.Path, json);
                        else DeleteFile(file.Path);
                    }
                }

                return true;
            }
            catch
            {
                // not a zip, or an entry that cannot be read
                return false;
            }
        }


        // === private helpers ===

        private PendingFile[] AllFiles => new[] { _settings, _windowStates, _pageState, _history };

        // deletes files and stops every later save;
        // flushes first, since Suspend drops every pending save, those of the other groups included
        private void Reset(params PendingFile[] files)
        {
            lock (_gate)
            {
                FlushAll();
                Suspend();

                foreach (PendingFile file in files)
                {
                    DeleteFile(file.Path);
                }
            }
        }

        // drops every pending save and refuses every later one
        private void Suspend()
        {
            _isSuspended = true;

            foreach (PendingFile file in AllFiles)
            {
                file.Timer?.Dispose();
                file.Timer = null;
                file.Json = null;
            }
        }

        // json loads as the type of file
        private bool Parses(PendingFile file, string json)
        {
            try
            {
                if (file == _settings) return JsonSerializer.Deserialize<AppSettingsData>(json, JsonOptions) != null;
                if (file == _windowStates) return JsonSerializer.Deserialize<Dictionary<string, WindowState>>(json, JsonOptions) != null;
                if (file == _history) return JsonSerializer.Deserialize<HistoryData>(json, JsonOptions) != null;
                return JsonSerializer.Deserialize<PageStateData>(json, JsonOptions) != null;
            }
            catch
            {
                return false;
            }
        }

        private static void DeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { /* best effort; a file that stays is read on the next start like any other */ }
        }

        // one file with its debounce timer and the json waiting to be written; null while nothing is pending
        private sealed class PendingFile
        {
            public PendingFile(string path)
            {
                Path = path;
            }

            public string Path { get; }
            public Timer? Timer { get; set; }
            public string? Json { get; set; }

            // the file is there but could not be read, so the app runs on the defaults of its area;
            // a save would replace the good file with them
            public bool IsUnread { get; set; }
        }

        // serializes data and starts the debounce of file again; a json still waiting is replaced
        private void QueueSave<T>(PendingFile file, T data)
        {
            string json = JsonSerializer.Serialize(data, JsonOptions);

            lock (_gate)
            {
                if (_isSuspended || file.IsUnread) return;

                file.Json = json;
                file.Timer?.Dispose();
                file.Timer = new Timer(_ => Flush(file), null, DebounceMs, Timeout.Infinite);
            }
        }

        // writes the pending json of file, if there is one;
        // a json that could not be written stays pending for the next flush, after the next change or on exit
        //
        // the write itself stays inside the lock, so an older json can never land after a newer one
        private void Flush(PendingFile file)
        {
            lock (_gate)
            {
                file.Timer?.Dispose();
                file.Timer = null;

                if (file.Json == null) return;

                if (WriteFile(file.Path, file.Json)) file.Json = null;
            }
        }

        // writes json through a temp file, so a crash mid write leaves the last good file and not half a file;
        // false when it could not be written
        private bool WriteFile(string path, string json)
        {
            try
            {
                Directory.CreateDirectory(_rootFolder);

                string temp = path + ".tmp";
                Retry(() =>
                {
                    File.WriteAllText(temp, json);
                    File.Move(temp, path, overwrite: true);
                    return true;
                });
                return true;
            }
            catch
            {
                // best effort; a failed save never takes the app down
                return false;
            }
        }

        // runs a file access up to FileAttempts times while another program holds the file;
        // the last failure is thrown
        // (Windows reports a move onto an open file as a denied access, not as a sharing violation)
        private static T Retry<T>(Func<T> access)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return access();
                }
                catch (Exception ex) when (attempt < FileAttempts && ex is (IOException or UnauthorizedAccessException))
                {
                    Thread.Sleep(FileRetryMs);
                }
            }
        }

        // the content of a file, which also notes whether a save may replace the file (see IsUnread)
        private T? LoadFile<T>(PendingFile file) where T : class
        {
            T? data = LoadFile<T>(file.Path, out bool isUnread);
            file.IsUnread = isUnread;
            return data;
        }

        // the content of a file; null when the file is missing, broken or cannot be read
        // (a broken file goes to the quarantine; isUnread is set only for one that cannot be read)
        private T? LoadFile<T>(string path, out bool isUnread) where T : class
        {
            isUnread = false;

            try
            {
                if (!File.Exists(path)) return null;

                return JsonSerializer.Deserialize<T>(Retry(() => File.ReadAllText(path)), JsonOptions);
            }
            catch (JsonException)
            {
                Quarantine(path);
                return null;
            }
            catch
            {
                // the file cannot be read right now (a lock, for instance) and stays as it is
                isUnread = true;
                return null;
            }
        }

        private string QuarantineFolder => Path.Combine(_rootFolder, QuarantineFolderName);

        // moves a broken file into the quarantine folder, with the time of the move in its name:
        // settings.json → quarantine\settings.json.corrupt-20270101-153000
        private void Quarantine(string path)
        {
            try
            {
                Directory.CreateDirectory(QuarantineFolder);

                string name = $"{Path.GetFileName(path)}{CorruptSuffix}{DateTime.Now:yyyyMMdd-HHmmss}";
                string target = Path.Combine(QuarantineFolder, name);
                File.Move(path, target, overwrite: true);

                // sets the write time to now, since QuarantineRetention counts from the move
                // (a move keeps the write time of the file)
                File.SetLastWriteTime(target, DateTime.Now);
            }
            catch { /* best effort; a file that could not be moved stays until the next save replaces it */ }
        }

        // deletes every file that has been in the quarantine longer than QuarantineRetention;
        // once per start
        private void TidyQuarantine()
        {
            try
            {
                if (!Directory.Exists(QuarantineFolder)) return;

                foreach (string kept in Directory.GetFiles(QuarantineFolder))
                {
                    if (DateTime.Now - File.GetLastWriteTime(kept) > QuarantineRetention) File.Delete(kept);
                }
            }
            catch { /* best effort; the next start tries again */ }
        }
    }
}
