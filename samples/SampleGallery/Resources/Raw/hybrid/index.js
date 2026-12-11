document.getElementById('greet').addEventListener('click', async () => {
  const name = document.getElementById('name').value;
  document.getElementById('greeting').textContent = await window.HybridWebView.InvokeDotNet('Greet', [name]);
});

document.getElementById('send').addEventListener('click', () =>
  window.HybridWebView.SendRawMessage(`Hello from JavaScript at ${new Date().toLocaleTimeString()}`));

window.addEventListener('HybridWebViewMessageReceived', e =>
  document.getElementById('message').textContent = e.detail.message);

// Called from .NET with InvokeJavaScriptAsync; returns the label it shows.
function setLevel(value) {
  document.getElementById('level').style.width = `${value}%`;
  const label = value < 34 ? 'Low' : value < 67 ? 'Medium' : 'High';
  document.getElementById('levelText').textContent = `${Math.round(value)}% (${label})`;
  return label;
}
