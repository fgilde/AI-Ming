using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Nextended.Core.Extensions;
using PowerAim.Config;
using PowerAim.Core;
using PowerAim.Other;
using PowerAim.UI.UILibrary;
using PowerAim.UI.Visuality;

namespace PowerAim;

/// <summary>The store: downloadable models grouped by game, their detail page, and the configs that go with them.</summary>
public partial class MainWindow
{
    private StoreCatalog _storeCatalog = StoreCatalog.Bundled();

    public async Task LoadStoreMenu()
    {
        // Fork must be first — it wins when both repos have a file of the same name
        // (see FileManager.RetrieveAndMergeFromRepos).
        (string owner, string repo, string subPath)[] repos =
        [
            (ApplicationConstants.RepoOwner, ApplicationConstants.RepoName, "models"),
            (ApplicationConstants.UpstreamRepoOwner, ApplicationConstants.UpstreamRepoName, "models"),
        ];

        (string owner, string repo, string subPath)[] configRepos =
        [
            (ApplicationConstants.RepoOwner, ApplicationConstants.RepoName, "configs"),
        ];

        try
        {
            var catalog = StoreCatalog.LoadAsync();
            Task models = FileManager.RetrieveAndMergeFromRepos(repos, Constants.ModelsBasePath, _availableModels, ".onnx");
            Task configs = FileManager.RetrieveAndMergeFromRepos(configRepos, Constants.ConfigBasePath, _availableConfigs, ".cfg");

            await Task.WhenAll(models, configs, catalog);
            _storeCatalog = catalog.Result;
            FillMenus();
        }
        catch (Exception e)
        {
            new NoticeBar(e.Message, 10000).Show();
            return;
        }

        Application.Current.Dispatcher.Invoke(FillStore);
    }

    private static string LocalPath(string folder, string name)
        => Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, folder, name));

    private void FillStore()
    {
        // Whatever got installed since the listing was fetched is no longer "downloadable".
        foreach (var name in _availableModels.Keys.Where(n => File.Exists(LocalPath(Constants.ModelsBasePath, n))).ToList())
            _availableModels.Remove(name);
        foreach (var name in _availableConfigs.Keys.Where(n => File.Exists(LocalPath(Constants.ConfigBasePath, n))).ToList())
            _availableConfigs.Remove(name);

        ModelStoreScroller.Children.Clear();
        var games = _availableModels.Values
            .GroupBy(file => _storeCatalog.GameFor(file.Name))
            .OrderBy(group => group.Key == null)
            .ThenBy(group => group.Key?.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
        {
            var rows = game
                .OrderByDescending(file => file.Name == game.Key?.Model)
                .ThenBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
                .Select(file => StoreRow(file, "models", game.Key));
            ModelStoreScroller.Children.Add(new StoreGameGroup(game.Key, game.Key?.Name ?? Locale.StoreOther, rows));
        }

        ConfigStoreScroller.Children.Clear();
        foreach (var file in _availableConfigs.Values.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            ConfigStoreScroller.Children.Add(StoreRow(file, "configs", _storeCatalog.GameFor(file.Name)));

        LackOfModelsText.Visibility = _availableModels.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LackOfConfigsText.Visibility = _availableConfigs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private ADownloadGateway StoreRow(GitHubFile file, string folder, StoreGame? game)
    {
        bool isConfig = folder == "configs";
        // A config is never dropped in as it is: it first takes over this machine's setup.
        var row = new ADownloadGateway(file.Name, folder, file.DownloadUrl, recommended: !isConfig && game?.Model == file.Name,
            download: isConfig ? async r => await InstallStoreConfigAsync(file.Name, r.Progress()) != null : null)
        {
            ToolTip = !isConfig && game?.Model == file.Name ? Locale.StoreRecommended : Locale.StoreDetailsHint,
        };
        row.DetailsRequested += r => _ = ShowStoreDetails(r, file, folder, game);
        row.Downloaded += r =>
        {
            (isConfig ? _availableConfigs : _availableModels).Remove(file.Name);
            if (isConfig) ConfigStoreScroller.Children.Remove(r);
            FillMenus();
        };
        return row;
    }

    private async Task ShowStoreDetails(ADownloadGateway row, GitHubFile file, string folder, StoreGame? game)
    {
        try
        {
            bool isModel = folder == "models";
            bool configAvailable = isModel && game?.Config is { } config
                && (_availableConfigs.ContainsKey(config) || File.Exists(LocalPath(Constants.ConfigBasePath, config)));
            var choice = StoreDetailDialog.Show(this, game, file.Name, $"github.com/{file.Owner}/{file.Repo}", configAvailable);
            if (choice == StoreChoice.Cancel) return;

            if (!isModel)
            {
                string? installed = null;
                if (await row.RunDownload(async () => (installed = await InstallStoreConfigAsync(file.Name, row.Progress())) != null))
                    LoadConfig(installed!);
                return;
            }

            if (!await row.RunDownload(() => ADownloadGateway.DownloadAsync(file.Name, "models", file.DownloadUrl, row.Progress())))
                return;
            if (choice == StoreChoice.WithConfig)
            {
                if (await InstallStoreConfigAsync(game!.Config!) is { } path)
                {
                    // The user picked this model, so the config runs it — also when it was tuned with another one.
                    LoadConfig(path, file.Name);
                    return;
                }
                new NoticeBar(string.Format(Locale.StoreConfigUnavailable, game.Config), 6000).Show();
            }
            LoadModel(file.Name);
        }
        catch (Exception ex)
        {
            new NoticeBar(string.Format(Locale.ErrorFormat, ex.Message), 6000).Show();
        }
    }

    /// <summary>
    ///     Puts a store config into <c>bin\configs</c> with this machine's own setup in it
    ///     (<see cref="StoreConfig.AdoptLocalSetup"/>). An installed config of that name is kept as it is.
    /// </summary>
    /// <returns>The config's full path, or null when it could not be downloaded.</returns>
    private async Task<string?> InstallStoreConfigAsync(string name, IProgress<double>? progress = null)
    {
        string path = LocalPath(Constants.ConfigBasePath, name);
        if (File.Exists(path)) return path;

        string? url = _availableConfigs.TryGetValue(name, out var file) ? file.DownloadUrl : null;
        // Under another extension first, so the config list does not pick up the file before it is adapted.
        string temp = name + ".download";
        if (!await ADownloadGateway.DownloadAsync(name, "configs", url, progress, saveAs: temp)) return null;
        string tempPath = LocalPath(Constants.ConfigBasePath, temp);
        try
        {
            File.WriteAllText(path, StoreConfig.AdoptLocalSetup(File.ReadAllText(tempPath), JsonSerializer.Serialize(AppConfig.Current)));
        }
        finally
        {
            File.Delete(tempPath);
        }

        _availableConfigs.Remove(name);
        if (ConfigStoreScroller.Children.OfType<ADownloadGateway>().FirstOrDefault(r => r.FileName == name) is { } row)
            ConfigStoreScroller.Children.Remove(row);
        return path;
    }

    /// <summary>Downloads a model by name from wherever the store listing found it (the fork when it is not listed).</summary>
    private async Task<bool> DownloadStoreModelAsync(string name)
    {
        var row = ModelStoreScroller.Children.OfType<StoreGameGroup>().SelectMany(g => g.Rows).FirstOrDefault(r => r.FileName == name);
        string? url = _availableModels.TryGetValue(name, out var file) ? file.DownloadUrl : null;
        if (row != null) return await row.RunDownload(() => ADownloadGateway.DownloadAsync(name, "models", url, row.Progress()));

        bool ok = await ADownloadGateway.DownloadAsync(name, "models", url);
        if (ok) _availableModels.Remove(name);
        return ok;
    }

    /// <summary>
    ///     The model a just-loaded config should run: the one it last ran, else the one it recommends. When that
    ///     model is not installed the user is asked once whether to download it.
    /// </summary>
    /// <returns>The model's file name, or null to fall back to the bundled default.</returns>
    private async Task<string?> ConfigModelAsync()
    {
        var (load, missing) = ConfigModel.Pick(Config.LastLoadedModel, Config.SuggestedModelName,
            name => File.Exists(LocalPath(Constants.ModelsBasePath, name)));
        if (load != null || missing == null || missing == ApplicationConstants.DefaultModel) return load;

        if (!MessageDialog.Confirm(string.Format(Locale.ConfigModelMissing, missing), Locale.SuggestedModel, this))
            return null;
        new NoticeBar(string.Format(Locale.StoreDownloading, missing), 4000).Show();
        return await DownloadStoreModelAsync(missing) ? missing : null;
    }
}
