// The DOM backend's types under the names the shared gallery (samples/SampleGallery) uses, so one page compiles against
// the DOM backend and the drawn ones (Skia, Impeller, Maui.Graphics) alike.
global using BackendPage = Microsoft.Maui.Platform.Web.WebPage;
global using BackendModalPresentationStyle = Microsoft.Maui.Platform.Web.WebModalPresentationStyle;
// UnhandledException is a static event on the application class here; the drawn backends have a diagnostics class.
global using BackendDiagnostics = Microsoft.Maui.Platform.Web.WebMauiApplication;
global using BackendRoot = Microsoft.Maui.Platform.Web.WebWindow;
global using BackendView = Microsoft.Maui.Platform.Web.WebElement;
global using BackendSemanticProperties = Microsoft.Maui.Platform.Web.WebSemanticProperties;
global using BackendDroppedFile = Microsoft.Maui.Platform.Web.WebDroppedFile;
