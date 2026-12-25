using Good.Family.App.Services;
using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class BackupPage : ContentPage
{
    private static readonly FilePickerFileType BackupType = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.iOS] = ["com.phillipfisher.goodfamily.backup", "public.data"],
        [DevicePlatform.Android] = ["*/*"],
        [DevicePlatform.WinUI] = [BackupFile.Extension],
    });

    private readonly AppServices _services;
    private FamilyBackup? _backup;
    private FamilyOverview? _current;

    public BackupPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
    }

    private void Report(string text)
    {
        StatusLabel.Text = text;
        SemanticScreenReader.Default.Announce(text);
    }

    private async void OnExport(object? sender, EventArgs e) => await this.TryAsync(async () =>
    {
        StatusLabel.Text = string.Empty;
        var folder = TemporaryFiles.NewExportFolder();
        var now = DateTimeOffset.Now;
        var path = Path.Combine(folder, FormattableString.Invariant($"Good Family {now:yyyy-MM-dd HHmm}{BackupFile.Extension}"));
        var family = await _services.Store.ExportAsync();
        bool saved;
        try
        {
            await using (var stream = File.Create(path))
            {
                await BackupFile.WriteAsync(family, stream, now);
            }

            saved = await BackupDestination.SaveAsync(path);
        }
        finally
        {
#if !IOS
            TemporaryFiles.ClearExports(); // iOS may still be reading it after the share sheet closes.
#endif
        }
#if !IOS
        Report(saved ? Labels.Format(AppResources.BackupSaved, Count(family.Profiles.Count)) : AppResources.BackupNotSaved);
#else
        Report(saved ? AppResources.BackupCheck : string.Empty);
#endif
    });

    private async void OnImport(object? sender, EventArgs e) => await this.TryAsync(async () =>
    {
        StatusLabel.Text = string.Empty;
        if (await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = AppResources.ChooseBackup, FileTypes = BackupType }) is not { } file)
        {
            return;
        }

        using var memory = new MemoryStream();
        try
        {
            await using var source = await file.OpenReadAsync();
            var buffer = new byte[64 * 1024];
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                if (memory.Length + read > BackupFile.MaxFileBytes)
                {
                    throw new BackupFormatException(AppResources.BackupTooLarge);
                }

                memory.Write(buffer, 0, read);
            }
        }
        finally
        {
            TemporaryFiles.Forget(file);
        }

        memory.Position = 0;
        _backup = await BackupFile.ReadAsync(memory);
        _current = await _services.Store.GetOverviewAsync();
        Merge.IsChecked = true;
        KeepExisting.IsChecked = true;
        Preview();
        RestorePanel.IsVisible = true;
    });

    private void OnMode(object? sender, CheckedChangedEventArgs e) => Preview();

    private void Preview()
    {
        if (_backup is null || _current is null)
        {
            return;
        }

        var here = _current.Profiles.Select(p => p.Id).ToHashSet();
        var matching = _backup.Profiles.Count(p => here.Contains(p.Id));
        var added = _backup.Profiles.Count - matching;
        var removed = here.Except(_backup.Profiles.Select(p => p.Id)).Count();
        var archived = _backup.Profiles.Count(p => p.Archived);
        var names = string.Join(", ", _backup.Profiles.Select(p => p.Name));
        PreviewLabel.Text = archived > 0
            ? Labels.Format(AppResources.BackupContentsArchived, Count(_backup.Profiles.Count), archived, names)
            : Labels.Format(AppResources.BackupContents, Count(_backup.Profiles.Count), names);
        ConflictPanel.IsVisible = Merge.IsChecked;
        ConflictLabel.Text = matching switch
        {
            0 => AppResources.ConflictNone,
            1 => AppResources.ConflictOne,
            _ => Labels.Format(AppResources.ConflictMany, matching),
        };
        var changes = ReplaceAll.IsChecked
            ? Labels.Format(AppResources.EffectReplace, Count(added), matching, removed)
            : UseBackup.IsChecked
                ? Labels.Format(AppResources.EffectUseBackup, Count(added), matching)
                : Labels.Format(AppResources.EffectKeep, Count(added), matching);
        var settings = ReplaceAll.IsChecked || UseBackup.IsChecked ? AppResources.EffectSettingsFromBackup
            : here.Count == 0 ? AppResources.EffectSettingsEmpty
            : AppResources.EffectSettingsStay;
        EffectLabel.Text = string.Join(' ', changes, settings, AppResources.EffectSavedGames);
    }

    private static string Count(int profiles) => profiles == 1 ? AppResources.OneProfile : Labels.Format(AppResources.Profiles, profiles);

    private async void OnRestore(object? sender, EventArgs e)
    {
        var replace = ReplaceAll.IsChecked;
        if (replace && !await DisplayAlertAsync(
            AppResources.ReplaceTitle,
            AppResources.ReplaceText,
            AppResources.Replace,
            AppResources.Cancel))
        {
            return;
        }

        await this.TryAsync(async () =>
        {
            var result = await _services.Store.RestoreAsync(
                _backup!,
                replace ? RestoreMode.Replace : RestoreMode.Merge,
                UseBackup.IsChecked ? RestoreConflict.UseBackup : RestoreConflict.KeepExisting);
            Close();
            Report(Labels.Format(AppResources.Restored, result.Added, result.Replaced, result.Kept, result.Removed));
        });
    }

    private void OnCancel(object? sender, EventArgs e) => Close();

    private void Close()
    {
        RestorePanel.IsVisible = false;
        _backup = null;
        _current = null;
    }
}
