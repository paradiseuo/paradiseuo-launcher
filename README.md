# ParadiseUO Launcher

Installs, updates, and launches the [ParadiseUO client](https://github.com/paradiseuo/paradiseuo-client).

## Installation

Download the latest [release](https://github.com/paradiseuo/paradiseuo-launcher/releases/latest) for your platform:

- **Windows and Linux:** unzip the matching platform ZIP into an empty folder and run `ParadiseUOLauncher`.
- **macOS:** unzip the `ParadiseUO-Launcher.osx-*.app.zip` asset and open `ParadiseUOLauncher.app`.

The launcher downloads the client on first run, then keeps it and itself up to date.

### Windows warning

The launcher is not code signed, so Windows may show "Windows protected your PC" the first time. Click **More info**, then **Run anyway**.

### macOS warning

The macOS app is not signed or notarized. On first launch, Control-click (or right-click) `ParadiseUOLauncher.app`, choose **Open**, then confirm. This is only needed the first time. If the only option is to move the file to the Trash, run this in Terminal from the folder that holds the app:

```
xattr -r -d com.apple.quarantine ./ParadiseUOLauncher.app
```

The app keeps profiles, settings, and the downloaded client in `~/Library/Application Support/ParadiseUO Launcher/`.

## License

GNU General Public License v3.0. See [LICENSE](LICENSE). This is a modified version of the [TazUO Launcher](https://github.com/PlayTazUO/TUO-Launcher).
