using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PowerAim.UI.Visuality;

namespace PowerAim.UI.UILibrary
{
    /// <summary>One downloadable file in the store: click the row for details, the arrow to just download it.</summary>
    public partial class ADownloadGateway : UserControl
    {
        private static readonly HttpClient httpClient = new();

        public string FileName { get; }

        /// <summary>The row itself was clicked (not the download arrow).</summary>
        public event Action<ADownloadGateway>? DetailsRequested;

        /// <summary>The file is on disk now (downloaded through this row or through its details).</summary>
        public event Action<ADownloadGateway>? Downloaded;

        /// <param name="download">What the arrow does instead of a plain file download (a config gets adapted first).</param>
        public ADownloadGateway(string Name, string Path, string? downloadUrl = null, bool recommended = false,
            Func<ADownloadGateway, Task<bool>>? download = null)
        {
            InitializeComponent();
            FileName = Name;
            Title.Content = Name;
            if (recommended)
            {
                Star.Visibility = Visibility.Visible;
                Title.Margin = new Thickness(18, 0, 0, 0);
            }

            System.Windows.Automation.AutomationProperties.SetName(TitleButton, Name);
            TitleButton.Click += (_, _) => DetailsRequested?.Invoke(this);

            DownloadButton.Click += async (s, e) =>
            {
                if (await RunDownload(() => download != null ? download(this) : DownloadAsync(Name, Path, downloadUrl, Progress())))
                    new NoticeBar(Locale.StoreDownloadDone, 4000).Show();
            };
        }

        /// <summary>Shows this row as busy while <paramref name="download"/> runs; the row goes away when it succeeded.</summary>
        public async Task<bool> RunDownload(Func<Task<bool>> download)
        {
            if (!DownloadButton.IsEnabled) return false;
            DownloadButton.IsEnabled = false;
            DownloadButton.Visibility = Visibility.Hidden;
            DownloadProgress.Visibility = Visibility.Visible;
            bool ok = false;
            try { ok = await download(); }
            catch (Exception ex) { new NoticeBar(string.Format(Locale.ErrorFormat, ex.Message), 5000).Show(); }
            DownloadProgress.Visibility = Visibility.Collapsed;
            DownloadButton.Visibility = Visibility.Visible;
            DownloadButton.IsEnabled = true;
            if (ok) Downloaded?.Invoke(this);
            return ok;
        }

        public IProgress<double> Progress() => new Progress<double>(p => DownloadProgress.Value = p * 100);

        /// <summary>
        ///     Downloads <paramref name="name"/> into <c>bin\&lt;folder&gt;</c>. Without a resolved
        ///     <paramref name="downloadUrl"/> (from the store listing) it comes from the fork's main branch.
        /// </summary>
        internal static async Task<bool> DownloadAsync(string name, string folder, string? downloadUrl = null,
            IProgress<double>? progress = null, string? saveAs = null)
        {
            var uri = new Uri(!string.IsNullOrEmpty(downloadUrl)
                ? downloadUrl
                : $"https://github.com/{ApplicationConstants.RepoOwner}/{ApplicationConstants.RepoName}/raw/main/{folder}/{Uri.EscapeDataString(name)}");
            if (!httpClient.DefaultRequestHeaders.Contains("User-Agent"))
                httpClient.DefaultRequestHeaders.Add("User-Agent", "PowerAim");

            using var response = await httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                new NoticeBar(string.Format(Locale.StoreDownloadFailed, name, (int)response.StatusCode), 5000).Show();
                return false;
            }

            // Always resolve against the app base directory. Relative "bin\models\..." fails when
            // the process cwd is not the publish folder (Explorer shortcuts, drag-drop, installers).
            var filePath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", folder, saveAs ?? name));
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

            // Into a .part file first: the folder is watched, and a half-written model must never show up as installed.
            var partPath = filePath + ".part";
            long? total = response.Content.Headers.ContentLength;
            await using (var source = await response.Content.ReadAsStreamAsync())
            await using (var target = File.Create(partPath))
            {
                var buffer = new byte[1 << 16];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0) progress?.Report((double)done / total.Value);
                }
            }
            File.Move(partPath, filePath, overwrite: true);
            return true;
        }
    }
}
