# Browser Essentials (`Platform.Maui.Web.Essentials`)

One package for every web head: the DOM backend and the Skia, Impeller and Maui.Graphics web hosts. Register it once
with `builder.UseWebEssentials()` (namespace `Microsoft.Maui.Essentials.Web`), then use the standard MAUI Essentials
APIs (`AppInfo.Name`, `DeviceInfo.Model`, `Preferences.Default`, ...). No `<script>` tag: its JS loads as a static web
asset.

| API | Web | Notes |
|---|---|---|
| AppInfo | yes | Name, package name, versions from the project's `ApplicationTitle`/`ApplicationId`/versions; theme; layout direction |
| DeviceInfo | yes | Model, manufacturer, OS version, platform, idiom |
| Connectivity | yes | Network access, profiles, change events |
| Battery | yes | Where the browser has the Battery API |
| DeviceDisplay | yes | Also `KeepScreenOn` via the Wake Lock API |
| FileSystem | yes | In-memory directories (lost on reload); app package files fetched from the site |
| Preferences | yes | `localStorage` |
| SecureStorage | **no** | Throws `PlatformNotSupportedException`: a browser has nowhere safe to keep secrets |
| FilePicker, MediaPicker | yes | Need a user gesture. `FilePickerFileType` throws on `net11.0`: use `PickAsync("image/*")` or `WebFilePickerFileTypes` (`Microsoft.Maui.Essentials.Web.Storage`) |
| TextToSpeech | yes | `speechSynthesis` |
| Clipboard | yes | Async Clipboard API; reads need a user gesture |
| Browser, Launcher, Share | yes | Web Share API with fallbacks |
| Map, Email, PhoneDialer, Sms | yes | URL schemes |
| Geolocation | yes | HTTPS or localhost only; the browser asks first |
| Accelerometer, Gyroscope, Compass, OrientationSensor | yes | Device motion/orientation events; need a user gesture on some browsers |
| Vibration, HapticFeedback | yes | `navigator.vibrate` |
| SemanticScreenReader | yes | ARIA live region |
| WebAuthenticator | yes | See `single-project-and-libraries.md` |
| Permissions | **no** | MAUI's `net11.0` build throws `NotImplementedInReferenceAssemblyException` |

Essentials facades are connected when the app is built (through MAUI's DI bridge). Code that runs while services are
configured should take the services from DI instead of the static facades.
