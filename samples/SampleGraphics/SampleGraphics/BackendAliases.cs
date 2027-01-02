// The drawn backend's types under the names the shared gallery (samples/SampleGallery) uses, so one page compiles
// against Skia, Impeller, Maui.Graphics and the DOM backend alike. Only backend library types: the core test project
// compiles this file with AccessibilityConformancePage.cs.
global using BackendPage = Microsoft.Maui.Platform.MauiGraphics.MgPage;
global using BackendModalPresentationStyle = Microsoft.Maui.Platform.MauiGraphics.MgModalPresentationStyle;
global using BackendSemanticProperties = Microsoft.Maui.Platform.MauiGraphics.MgSemanticProperties;
global using BackendViewProperties = Microsoft.Maui.Platform.MauiGraphics.MgViewProperties;
global using BackendLiveSetting = Microsoft.Maui.Platform.MauiGraphics.MgLiveSetting;
global using BackendLandmark = Microsoft.Maui.Platform.MauiGraphics.MgLandmark;
global using BackendAccessibility = Microsoft.Maui.Platform.MauiGraphics.MgAccessibility;
global using BackendDiagnostics = Microsoft.Maui.Platform.MauiGraphics.MgDiagnostics;
global using BackendRoot = Microsoft.Maui.Platform.MauiGraphics.MgRoot;
global using BackendView = Microsoft.Maui.Platform.MauiGraphics.MgView;
global using BackendGraphics = Microsoft.Maui.Platform.MauiGraphics.MgGraphics;
global using BackendCanvas = Microsoft.Maui.Platform.MauiGraphics.MgCanvas;
global using BackendPaints = Microsoft.Maui.Platform.MauiGraphics.MgPaints;
global using Render = Microsoft.Maui.Platform.MauiGraphics;
global using BackendDroppedFile = Microsoft.Maui.Platform.MauiGraphics.MgDroppedFile;
