// The drawn backend's types under the names the shared gallery (samples/SampleGallery) uses, so one page compiles
// against Skia, Impeller, Maui.Graphics and the DOM backend alike. Only backend library types: the core test project
// compiles this file with AccessibilityConformancePage.cs.
global using BackendPage = Microsoft.Maui.Platform.Skia.SkiaPage;
global using BackendModalPresentationStyle = Microsoft.Maui.Platform.Skia.SkiaModalPresentationStyle;
global using BackendSemanticProperties = Microsoft.Maui.Platform.Skia.SkiaSemanticProperties;
global using BackendViewProperties = Microsoft.Maui.Platform.Skia.SkiaViewProperties;
global using BackendLiveSetting = Microsoft.Maui.Platform.Skia.SkiaLiveSetting;
global using BackendLandmark = Microsoft.Maui.Platform.Skia.SkiaLandmark;
global using BackendAccessibility = Microsoft.Maui.Platform.Skia.SkiaAccessibility;
global using BackendDiagnostics = Microsoft.Maui.Platform.Skia.SkiaDiagnostics;
global using BackendRoot = Microsoft.Maui.Platform.Skia.SkiaRoot;
global using BackendView = Microsoft.Maui.Platform.Skia.SkiaView;
global using BackendDroppedFile = Microsoft.Maui.Platform.Skia.SkiaDroppedFile;
