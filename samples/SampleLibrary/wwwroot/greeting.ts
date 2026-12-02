// Compiled to greeting.js by Microsoft.TypeScript.MSBuild and imported as the "sample-greeting" [JSImport] module.

export function greet(name: string): string {
    const hour = new Date().getHours();
    const part = hour < 12 ? 'morning' : hour < 18 ? 'afternoon' : 'evening';
    return `Good ${part}, ${name}, from TypeScript`;
}

export function userAgent(): string {
    return navigator.userAgent;
}
