# Bundled catalog

A copy of [Good.Frame's official catalog](https://github.com/phillipfisher/Good.Frame/blob/main/catalog/games.json), used on first launch and offline. `good-frame.ref` holds the exact commit it came from.

To update it, change `good-frame.ref` and run `bash eng/sync-catalog.sh`. CI fails if the copy and the pinned commit differ. Never edit the copy: Good.Frame decides names, status and the permanent game IDs.

This is not the [Good.Games portfolio list](https://github.com/phillipfisher/Good.Games/blob/main/catalog/games.json), which also contains Good Family and must never be loaded by the app.
