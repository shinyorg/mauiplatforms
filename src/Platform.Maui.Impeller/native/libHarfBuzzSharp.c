// HarfBuzzSharp's P/Invokes name the module "libHarfBuzzSharp". On the web the app links one HarfBuzz: the one inside
// libimpeller.a (Skia's text stack in Impeller is built on it); HarfBuzzSharp's own archive would duplicate every
// symbol. This file only gives .NET's static P/Invoke table a module of that name, so HarfBuzzSharp's calls bind to the
// hb_* functions libimpeller.a defines.
int platform_maui_impeller_harfbuzz_module;
