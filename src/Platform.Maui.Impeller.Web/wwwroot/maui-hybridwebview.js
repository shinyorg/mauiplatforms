// .NET MAUI's window.HybridWebView API for a HybridWebView page on the Impeller web backend. The page runs in a
// same-origin iframe, and HybridWebViewHandler gives it a host object (window.__mauiHybridHost) in
// place of a native web view's message channel. The API and message formats match .NET MAUI's own
// HybridWebView.js, so pages written for the native platforms run unchanged.
(() => {
    const host = window.__mauiHybridHost;
    if (!host) {
        console.error('[maui-impeller] This HybridWebView page has no host: it must be loaded by a HybridWebView.');
    }

    function sendRawMessage(message) {
        host?.onMessage(String(message));
    }

    async function invokeDotNet(methodName, paramValues) {
        const body = { MethodName: methodName };
        if (paramValues !== undefined) {
            if (!Array.isArray(paramValues)) paramValues = [paramValues];
            if (paramValues.length > 0) body.ParamValues = paramValues.map(v => JSON.stringify(v));
        }
        const id = String(host.nextId++);
        const json = await new Promise(resolve => {
            host.pending.set(id, resolve);
            host.onInvoke(id, JSON.stringify(body));
        });
        const response = JSON.parse(json);
        if (!response) return null;
        if (response.IsError) {
            const error = new Error(response.ErrorMessage || 'Unknown error occurred in .NET method');
            if (response.ErrorType) error.dotNetErrorType = response.ErrorType;
            if (response.ErrorStackTrace) error.dotNetStackTrace = response.ErrorStackTrace;
            throw error;
        }
        return response.IsJson ? JSON.parse(response.Result) : response.Result;
    }

    window.HybridWebView = {
        SendRawMessage: sendRawMessage,
        InvokeDotNet: invokeDotNet,
    };
})();
