import { dotnet } from './_framework/dotnet.js';

// No top-level await (Chromium 89+), so the page also starts in older web engines (LG webOS 22's is Chromium 87).
(async () => {
    const { runMain } = await dotnet.create();
    await runMain();
    document.getElementById('maui-loading')?.remove();
})();
