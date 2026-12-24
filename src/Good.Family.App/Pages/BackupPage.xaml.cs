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
        var folder = Path.Combine(FileSystem.Current.CacheDirectory, "backup");
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true); // Never leave readable PINs behind from an earlier export.
        }

        Directory.CreateDirectory(folder);
        var now = DateTimeOffset.Now;
        var path = Path.Combine(folder, $"Good Family {now:yyyy-MM-dd HHmm}{BackupFile.Extension}");
        var family = await _services.Store.ExportAsync();
        await using (var stream = File.Create(path))
        {
            await BackupFile.WriteAsync(family, stream, now);
        }

        var saved = await BackupDestination.SaveAsync(path);
#if !IOS
        Directory.Delete(folder, true); // iOS may still be reading it after the share sheet closes.
        Report(saved ? $"Backup saved with {family.Profiles.Count} profiles." : "No backup was saved.");
#else
        Report(saved ? "Check that the backup is where you chose to save it." : string.Empty);
#endif
    });

    private async void OnImport(object? sender, EventArgs e) => await this.TryAsync(async () =>
    {
        StatusLabel.Text = string.Empty;
        if (await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a Good Family backup", FileTypes = BackupType }) is not { } file)
        {
            return;
        }

        await using var source = await file.OpenReadAsync();
        using var memory = new MemoryStream();
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            if (memory.Length + read > BackupFile.MaxFileBytes)
            {
                throw new BackupFormatException("This backup is too large.");
            }

            memory.Write(buffer, 0, read);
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
        PreviewLabel.Text = $"The backup has {Count(_backup.Profiles.Count)}{(archived > 0 ? $", {archived} archived" : string.Empty)}: {string.Join(", ", _backup.Profiles.Select(p => p.Name))}.";
        ConflictPanel.IsVisible = Merge.IsChecked;
        ConflictLabel.Text = matching > 0
            ? $"{Count(matching)} in the backup {(matching == 1 ? "is" : "are")} already here. For matching profiles, the Family PIN and startup setting:"
            : "For the Family PIN and startup setting:";
        EffectLabel.Text = ReplaceAll.IsChecked
            ? $"{Count(added)} added, {matching} replaced, {removed} removed. The Family PIN and settings come from the backup. Saved games are not touched."
            : UseBackup.IsChecked
                ? $"{Count(added)} added, {matching} replaced. The Family PIN and settings come from the backup. Saved games are not touched."
                : $"{Count(added)} added, {matching} left as they are. {(here.Count == 0 ? "This family is empty, so settings come from the backup." : "The Family PIN and settings here stay the same.")} Saved games are not touched.";
    }

    private static string Count(int profiles) => profiles == 1 ? "1 profile" : $"{profiles} profiles";

    private async void OnRestore(object? sender, EventArgs e)
    {
        var replace = ReplaceAll.IsChecked;
        if (replace && !await DisplayAlertAsync(
            "Replace this family?",
            "Profiles that aren't in the backup are removed, and all PINs and limits change to the backup's. Saved games are not deleted.",
            "Replace",
            "Cancel"))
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
            Report($"Restored. {result.Added} added, {result.Replaced} replaced, {result.Kept} kept, {result.Removed} removed.");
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
