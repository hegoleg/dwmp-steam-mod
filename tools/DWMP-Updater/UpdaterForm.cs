using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dwmp.Updater
{
    internal sealed class UpdaterForm : Form
    {
        private readonly AppConfig _config;
        private readonly string _startupGameDir;

        private readonly Label _currentLabel;
        private readonly Label _latestLabel;
        private readonly Label _folderLabel;
        private readonly Label _statusLabel;
        private readonly Label _hintLabel;
        private readonly ProgressBar _progress;
        private readonly Button _updateButton;
        private readonly Button _playButton;
        private readonly Button _browseButton;

        private string _gameDir;
        private string _localVersion;
        private UpdateManifest _manifest;
        private bool _busy;
        private bool _installing;
        private bool _startupRan;

        public UpdaterForm(string gameDirOverride)
        {
            _startupGameDir = gameDirOverride;
            _config = AppConfig.Load();

            Text = "DWMP Updater";
            ClientSize = new Size(600, 330);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            Label header = new Label();
            header.Text = "DWMP Steam Mod Updater";
            header.Font = new Font("Segoe UI", 15.75F, FontStyle.Bold, GraphicsUnit.Point);
            header.Location = new Point(16, 14);
            header.Size = new Size(568, 30);

            _currentLabel = new Label();
            _currentLabel.Text = "Installed version: not found";
            _currentLabel.Location = new Point(16, 52);
            _currentLabel.Size = new Size(568, 20);

            _latestLabel = new Label();
            _latestLabel.Text = "Latest version: checking...";
            _latestLabel.Location = new Point(16, 74);
            _latestLabel.Size = new Size(568, 20);

            _folderLabel = new Label();
            _folderLabel.Text = "Game folder: not found";
            _folderLabel.ForeColor = SystemColors.GrayText;
            _folderLabel.AutoEllipsis = true;
            _folderLabel.Location = new Point(16, 96);
            _folderLabel.Size = new Size(568, 20);

            _statusLabel = new Label();
            _statusLabel.Text = "Starting...";
            _statusLabel.Location = new Point(16, 124);
            _statusLabel.Size = new Size(568, 46);
            _statusLabel.AutoEllipsis = true;

            _progress = new ProgressBar();
            _progress.Location = new Point(16, 178);
            _progress.Size = new Size(568, 18);
            _progress.Minimum = 0;
            _progress.Maximum = 100;

            _hintLabel = new Label();
            _hintLabel.Text =
                "Updates are downloaded only from GitHub and checked against a SHA-256 hash. " +
                "DummyWar_MP.ini, winhttp.dll, steam_api64.dll and steam_appid.txt are not touched.";
            _hintLabel.ForeColor = SystemColors.GrayText;
            _hintLabel.Location = new Point(16, 206);
            _hintLabel.Size = new Size(568, 44);

            _browseButton = CreateButton("BROWSE", 16, 282, 110);
            _browseButton.Click += browseButton_Click;

            _playButton = CreateButton("PLAY", 356, 282, 100);
            _playButton.Click += playButton_Click;

            _updateButton = CreateButton("UPDATE", 464, 282, 120);
            _updateButton.Click += updateButton_Click;
            _updateButton.Enabled = false;
            _updateButton.Font = new Font(_updateButton.Font, FontStyle.Bold);

            _playButton.Enabled = false;

            AcceptButton = _updateButton;

            Controls.Add(header);
            Controls.Add(_currentLabel);
            Controls.Add(_latestLabel);
            Controls.Add(_folderLabel);
            Controls.Add(_statusLabel);
            Controls.Add(_progress);
            Controls.Add(_hintLabel);
            Controls.Add(_browseButton);
            Controls.Add(_playButton);
            Controls.Add(_updateButton);
        }

        private static Button CreateButton(string text, int x, int y, int width)
        {
            Button button = new Button();
            button.Text = text;
            button.Location = new Point(x, y);
            button.Size = new Size(width, 32);
            button.UseVisualStyleBackColor = true;
            return button;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startupRan)
            {
                return;
            }
            _startupRan = true;
            BeginInvoke(new MethodInvoker(Startup));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_installing)
            {
                e.Cancel = true;
                MessageBox.Show(
                    this,
                    "The update is being installed. Please wait for it to finish.",
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            base.OnFormClosing(e);
        }

        private void Startup()
        {
            if (!string.IsNullOrEmpty(_startupGameDir) && !GameLocator.IsGameDirectory(_startupGameDir))
            {
                MessageBox.Show(
                    this,
                    "The folder passed with --dir does not contain DummyWar.exe:\r\n" + _startupGameDir,
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            _gameDir = GameLocator.Find(_startupGameDir, _config);
            if (_gameDir == null)
            {
                // First run: ask once, then save the answer.
                if (!BrowseForGame(true))
                {
                    _statusLabel.Text =
                        "Game folder not found. Press BROWSE and select the folder that contains DummyWar.exe.";
                }
            }
            else
            {
                SaveGameDir();
            }

            RefreshGameState();
            StartCheck(false);
        }

        private async void StartCheck(bool userInitiated)
        {
            await CheckForUpdatesAsync(userInitiated);
        }

        private async Task CheckForUpdatesAsync(bool userInitiated)
        {
            if (_busy)
            {
                return;
            }

            SetBusy(true);
            _progress.Style = ProgressBarStyle.Marquee;
            _progress.MarqueeAnimationSpeed = 30;
            _statusLabel.Text = "Checking for updates...";

            try
            {
                UpdateManifest manifest = await Task.Run(delegate
                {
                    return UpdateClient.FetchManifest(_config.ManifestUrl);
                });

                _manifest = manifest;
                _latestLabel.Text = "Latest version: " + manifest.Version;
                RefreshAvailability();

                if (_gameDir == null)
                {
                    _statusLabel.Text =
                        "Game folder not found. Press BROWSE and select the folder that contains DummyWar.exe.";
                }
                else if (IsUpdateAvailable())
                {
                    _statusLabel.Text = "Update available: " + DisplayLocalVersion() +
                                        " -> " + manifest.Version + ". Press UPDATE.";
                }
                else
                {
                    _statusLabel.Text = "You have the latest version (" + DisplayLocalVersion() + ").";
                }
            }
            catch (Exception ex)
            {
                _manifest = null;
                _latestLabel.Text = "Latest version: unknown";
                _statusLabel.Text = "Update check failed: " + DescribeError(ex);
                RefreshAvailability();

                if (userInitiated)
                {
                    MessageBox.Show(
                        this,
                        DescribeError(ex),
                        "DWMP Updater",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
            finally
            {
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.MarqueeAnimationSpeed = 0;
                _progress.Value = 0;
                SetBusy(false);
            }
        }

        private async Task RunUpdateAsync()
        {
            if (_busy)
            {
                return;
            }

            if (_gameDir == null)
            {
                if (!BrowseForGame(false))
                {
                    return;
                }
            }

            SetBusy(true);
            bool success = false;

            try
            {
                RefreshGameState();
                _progress.Style = ProgressBarStyle.Marquee;
                _progress.MarqueeAnimationSpeed = 30;
                _statusLabel.Text = "Checking the latest version...";

                UpdateManifest manifest = await Task.Run(delegate
                {
                    return UpdateClient.FetchManifest(_config.ManifestUrl);
                });

                _manifest = manifest;
                _latestLabel.Text = "Latest version: " + manifest.Version;
                RefreshAvailability();

                if (!IsUpdateAvailable())
                {
                    _statusLabel.Text = "You already have the latest version (" + DisplayLocalVersion() + ").";
                    MessageBox.Show(
                        this,
                        "You already have the latest version (" + DisplayLocalVersion() + ").",
                        "DWMP Updater",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                if (GameProcess.IsRunning())
                {
                    DialogResult answer = MessageBox.Show(
                        this,
                        "DummyWar is running. Close it and install the update?",
                        "DWMP Updater",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);

                    if (answer != DialogResult.Yes)
                    {
                        _statusLabel.Text = "Update cancelled.";
                        return;
                    }

                    _statusLabel.Text = "Closing DummyWar...";
                    bool closed = await Task.Run(delegate
                    {
                        return GameProcess.TryClose(8);
                    });

                    if (!closed)
                    {
                        answer = MessageBox.Show(
                            this,
                            "DummyWar did not close. Force close it?\r\n\r\nUnsaved game progress will be lost.",
                            "DWMP Updater",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning);

                        if (answer != DialogResult.Yes)
                        {
                            _statusLabel.Text = "Update cancelled.";
                            return;
                        }

                        await Task.Run(delegate
                        {
                            GameProcess.ForceKill(5);
                        });

                        if (GameProcess.IsRunning())
                        {
                            throw new GameRunningException();
                        }
                    }
                }

                _progress.Style = ProgressBarStyle.Continuous;
                _progress.Value = 0;
                _statusLabel.Text = "Downloading update " + manifest.Version + "...";

                IProgress<int> progress = new Progress<int>(delegate(int value)
                {
                    if (IsDisposed)
                    {
                        return;
                    }
                    if (value < 0)
                    {
                        value = 0;
                    }
                    if (value > 100)
                    {
                        value = 100;
                    }
                    _progress.Value = value;
                });

                string localVersion = _localVersion;
                _installing = true;

                UpdateResult result = await Task.Run(delegate
                {
                    return UpdateInstaller.Install(_gameDir, manifest, localVersion, progress);
                });

                _installing = false;
                success = true;
                _localVersion = LocalVersion.Read(_gameDir);
                _currentLabel.Text = "Installed version: " + DisplayLocalVersion();
                _statusLabel.Text = "Updated to " + result.NewVersion + ". Old DLL backup: " +
                                    (result.BackupPath == null
                                        ? "none (no previous DLL)"
                                        : Path.GetFileName(result.BackupPath));
                RefreshAvailability();

                MessageBox.Show(
                    this,
                    "DWMP Steam Mod updated to " + result.NewVersion +
                    ".\r\n\r\nPress PLAY to start the game.",
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                _installing = false;
                _statusLabel.Text = "Update failed: " + DescribeError(ex);
                MessageBox.Show(
                    this,
                    DescribeError(ex),
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                _installing = false;
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.MarqueeAnimationSpeed = 0;
                if (!success)
                {
                    _progress.Value = 0;
                }
                SetBusy(false);
            }
        }

        private bool BrowseForGame(bool startup)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select the DummyWar game folder (the folder that contains DummyWar.exe).";
                dialog.ShowNewFolderButton = false;

                string initial = _gameDir;
                if (string.IsNullOrEmpty(initial) && Directory.Exists(@"C:\Games"))
                {
                    initial = @"C:\Games";
                }
                if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial))
                {
                    dialog.SelectedPath = initial;
                }

                DialogResult result;
                try
                {
                    result = dialog.ShowDialog(this);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        this,
                        "Could not open the folder picker: " + ex.Message,
                        "DWMP Updater",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return false;
                }

                if (result != DialogResult.OK)
                {
                    return false;
                }

                string chosen = dialog.SelectedPath;
                if (!GameLocator.IsGameDirectory(chosen))
                {
                    MessageBox.Show(
                        this,
                        "DummyWar.exe was not found in:\r\n" + chosen +
                        "\r\n\r\nSelect the folder that contains DummyWar.exe.",
                        "DWMP Updater",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return false;
                }

                _gameDir = chosen;
                SaveGameDir();
                RefreshGameState();
                return true;
            }
        }

        private void SaveGameDir()
        {
            if (string.IsNullOrEmpty(_gameDir))
            {
                return;
            }

            try
            {
                _config.SaveGameDir(_gameDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "The game folder was found, but DWMP-Updater.ini could not be saved next to the updater:\r\n" +
                    ex.Message +
                    "\r\n\r\nThe updater will search for the game again next time.",
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void RefreshGameState()
        {
            _localVersion = null;
            if (_gameDir != null)
            {
                try
                {
                    _localVersion = LocalVersion.Read(_gameDir);
                }
                catch (Exception ex)
                {
                    _statusLabel.Text = "Could not read version.txt: " + DescribeError(ex);
                }
            }

            _currentLabel.Text = "Installed version: " + DisplayLocalVersion();
            _folderLabel.Text = _gameDir == null
                ? "Game folder: not found"
                : "Game folder: " + _gameDir;
            RefreshAvailability();
        }

        private void RefreshAvailability()
        {
            bool hasGame = _gameDir != null &&
                           File.Exists(Path.Combine(_gameDir, "DummyWar.exe"));
            _playButton.Enabled = !_busy && hasGame;
            _updateButton.Enabled = !_busy && IsUpdateAvailable();
        }

        private bool IsUpdateAvailable()
        {
            if (_gameDir == null || _manifest == null)
            {
                return false;
            }

            try
            {
                return VersionUtil.IsNewer(_manifest.Version, _localVersion);
            }
            catch
            {
                return false;
            }
        }

        private string DisplayLocalVersion()
        {
            return string.IsNullOrEmpty(_localVersion) ? "not found" : _localVersion;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _browseButton.Enabled = !busy;
            UseWaitCursor = busy;
            RefreshAvailability();
        }

        private async void browseButton_Click(object sender, EventArgs e)
        {
            if (_busy)
            {
                return;
            }

            if (BrowseForGame(false))
            {
                await CheckForUpdatesAsync(false);
            }
        }

        private async void updateButton_Click(object sender, EventArgs e)
        {
            await RunUpdateAsync();
        }

        private void playButton_Click(object sender, EventArgs e)
        {
            if (_gameDir == null)
            {
                if (!BrowseForGame(false))
                {
                    return;
                }
            }

            if (GameProcess.IsRunning())
            {
                MessageBox.Show(
                    this,
                    "DummyWar is already running.",
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            string batch = Path.Combine(_gameDir, "DummyWar_MP.bat");
            string executable = Path.Combine(_gameDir, "DummyWar.exe");

            try
            {
                ProcessStartInfo start = new ProcessStartInfo();
                start.WorkingDirectory = _gameDir;
                start.UseShellExecute = true;

                if (File.Exists(batch))
                {
                    start.FileName = batch;
                }
                else if (File.Exists(executable))
                {
                    start.FileName = executable;
                    start.Arguments = "--doorstop-enabled true";
                }
                else
                {
                    MessageBox.Show(
                        this,
                        "DummyWar.exe was not found in:\r\n" + _gameDir,
                        "DWMP Updater",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                using (Process process = Process.Start(start))
                {
                }
            }
            catch (Win32Exception ex)
            {
                MessageBox.Show(
                    this,
                    "Could not start DummyWar: " + ex.Message,
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "Could not start DummyWar: " + ex.Message,
                    "DWMP Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string DescribeError(Exception ex)
        {
            if (ex == null)
            {
                return "Unknown error.";
            }

            if (ex is UnauthorizedAccessException || ex is SecurityException)
            {
                return "Access denied while writing to the game folder.\r\n\r\n" +
                       "Close DummyWar and run DWMP-Updater.exe as administrator, then try again.";
            }

            if (ex is HashMismatchException)
            {
                return ex.Message + "\r\n\r\nNothing was installed. Please try again later.";
            }

            if (ex is GameRunningException)
            {
                return "DummyWar is still running. Close the game and try again.";
            }

            if (ex is ManifestException)
            {
                return ex.Message;
            }

            WebException web = ex as WebException;
            if (web != null)
            {
                if (web.Status == WebExceptionStatus.NameResolutionFailure ||
                    web.Status == WebExceptionStatus.ConnectFailure ||
                    web.Status == WebExceptionStatus.Timeout)
                {
                    return "Could not connect to GitHub. Check your internet connection and try again.";
                }

                if (web.Status == WebExceptionStatus.TrustFailure ||
                    web.Status == WebExceptionStatus.SecureChannelFailure)
                {
                    return "Could not establish a secure TLS connection to GitHub. " +
                           "Check the system date/time and TLS settings, then try again.";
                }

                HttpWebResponse response = web.Response as HttpWebResponse;
                if (response != null)
                {
                    return "The update server returned HTTP " + (int)response.StatusCode +
                           " (" + response.StatusCode + "). The update may not be published yet.";
                }

                return "Download failed: " + web.Message;
            }

            if (ex is InvalidDataException)
            {
                return "The downloaded update is invalid: " + ex.Message +
                       "\r\n\r\nNothing was installed.";
            }

            if (ex is IOException)
            {
                return "File error: " + ex.Message +
                       "\r\n\r\nClose DummyWar and try again. " +
                       "If access is denied, run DWMP-Updater.exe as administrator.";
            }

            return ex.Message;
        }
    }
}
