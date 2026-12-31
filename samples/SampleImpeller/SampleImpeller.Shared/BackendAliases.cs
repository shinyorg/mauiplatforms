// The drawn backend's types under the names the shared gallery (samples/SampleGallery) uses, so one page compiles
// against Skia, Impeller, Maui.Graphics and the DOM backend alike. Only backend library types: the core test project
// compiles this file with AccessibilityConformancePage.cs.
global using BackendPage = Microsoft.Maui.Platform.Impeller.ImpellerPage;
global using BackendModalPresentationStyle = Microsoft.Maui.Platform.Impeller.ImpellerModalPresentationStyle;
global using BackendSemanticProperties = Microsoft.Maui.Platform.Impeller.ImpellerSemanticProperties;
global using BackendViewProperties = Microsoft.Maui.Platform.Impeller.ImpellerViewProperties;
global using BackendLiveSetting = Microsoft.Maui.Platform.Impeller.ImpellerLiveSetting;
global using BackendLandmark = Microsoft.Maui.Platform.Impeller.ImpellerLandmark;
global using BackendAccessibility = Microsoft.Maui.Platform.Impeller.ImpellerAccessibility;
global using BackendDiagnostics = Microsoft.Maui.Platform.Impeller.ImpellerDiagnostics;
global using BackendRoot = Microsoft.Maui.Platform.Impeller.ImpellerRoot;
global using BackendView = Microsoft.Maui.Platform.Impeller.ImpellerView;
global using BackendGraphics = Microsoft.Maui.Platform.Impeller.ImpellerGraphics;
global using BackendCanvas = Microsoft.Maui.Platform.Impeller.ImpellerCanvas;
global using BackendPaints = Microsoft.Maui.Platform.Impeller.ImpellerPaints;
global using Render = Microsoft.Maui.Platform.Impeller;
global using BackendDroppedFile = Microsoft.Maui.Platform.Impeller.ImpellerDroppedFile;
