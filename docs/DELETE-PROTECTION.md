# Prevent In-Game Deletes: guide for games

A parent can switch on **Prevent In-Game Deletes** for a profile in Good Family. That player then cannot delete or reset progress in a game unless somebody enters the Family PIN. It is off by default and meant for young children.

Every participating game has to ask before it destroys progress. Good Family cannot do that for the game. Needs `Good.Family.Client` 0.1.0-preview.3 or later, which a game receives through a Good.Frame version that pins it.

## Rules

1. **Keep every delete and reset button visible and enabled** for protected players. Do not hide, gray out or relabel them. Pressing one opens the PIN prompt, so a parent can help on the spot.
2. **Ask before every action that destroys progress**, wherever it starts: menu, swipe, long press, keyboard shortcut, completion screen or settings.
3. **One approval allows one action.** Do not remember it, and ask again for the next one.
4. **Ask first, then show the game's own "Are you sure?"** Keep that confirmation; the PIN does not replace it.
5. **Do not check the setting or the PIN yourself.** Do not store either one, and never log the PIN.
6. **When the answer is no, change nothing.** The shared prompt has already explained why.

## What to protect

| Ask first | Do not ask |
|---|---|
| Delete a picture, puzzle, creation or save | Undo, erase or an ordinary move during play |
| Reset or restart a level when stored progress is lost | Replay a level when the best result is kept |
| Clear completed work, delete all, reset the game | Remove a download that can be fetched again while progress stays |
| Reset statistics, achievements or earned frames | Settings such as sound or colors |
| Restore a backup or import that replaces current progress | Export a backup, or an import that only adds |

When unsure: if the player cannot get it back by playing on normally, ask.

Good Family's own actions are not in-game deletes. `SaveAndCloseAsync` and `MigrateAsync` must never ask.

## MAUI games

`UseGoodFrame` and `AddGoodFamilyClient` register `FamilyDeleteGuard`. Inject it, and put one call in front of each action:

```csharp
using Good.Family.Client.Views;

private async void OnDeleteClicked(object? sender, EventArgs e)
{
    if (!await _deleteGuard.AllowAsync(this, $"Delete {picture.Name}"))
    {
        return;
    }

    if (await DisplayAlertAsync("Delete picture?", "This can't be undone.", "Delete", "Cancel"))
    {
        await _pictures.DeleteAsync(picture.Id);
    }
}
```

- `AllowAsync` returns true at once, without a prompt, when the player is not protected. Call it every time and do not look at the setting first.
- Call it on the UI thread. The text names the action for the parent; use the game's localized words.
- Playtime does not count while the prompt is open.
- It returns false when the prompt is cancelled, and also when the session ends behind it. Do not touch the save after false.
- The prompt uses the game's `FamilyTheme`. Localize it through `FamilyStrings`: `AskParent`, `ApproveDeleteExplanation`, `AllowOnce`, `NoFamilyPinForDelete`, `DeleteUnavailable`.

## Games with their own screens

Use `FamilyClient` directly and draw the prompt yourself:

1. Call `RequestDeleteAsync()` when the button is pressed.
2. On `NeedsFamilyPin`, show a masked numeric entry inside `SuspendCountingAsync()` and call `RequestDeleteWithPinAsync(pin)`.

| `DeleteOutcome` | Do this |
|---|---|
| `Allowed` | Go ahead with this one action |
| `NeedsFamilyPin` | Ask for the Family PIN |
| `WrongPin`, `RetryLater` | Show the error and wait for `RetryAfter` (five seconds, shared with extra time) |
| `NoFamilyPin` | Explain that a parent can set a Family PIN, or switch the protection off, in Good Family |
| `Unavailable` | The session ended. Change nothing |
| `StoreUnavailable` | Family data could not be read. Change nothing and offer to try again later |

## Behavior to expect

- The setting is read again for every request, so a change in Good Family applies to the next press.
- Without a Family PIN, a protected player cannot delete anything in games. Good Family warns the parent about this in the profile editor.
- On Android without Good Family, nothing is protected. A Good Family app older than this feature never reports the setting, so nothing is protected there either.
- Games with an older package keep working and ignore the setting.
- Uninstalling a game or clearing its data in the system settings cannot be prevented.

## Test in each game

- [ ] Not protected: every delete and reset works as before, without a prompt.
- [ ] Protected: every action from the first column above opens the prompt, and its button looks the same as before.
- [ ] Cancel, the system back action and a wrong PIN leave the progress unchanged, also after a restart.
- [ ] The right PIN allows that one action, and the next one asks again.
- [ ] No Family PIN: the explanation appears and nothing is deleted.
- [ ] The prompt works in light and dark mode, with large text and with a screen reader.
