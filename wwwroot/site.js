const code = document.querySelector('#code');
const status = document.querySelector('#status');
const list = document.querySelector('#file-list');
const upload = document.querySelector('#upload');
const reload = document.querySelector('#reload');
const progress = document.querySelector('#progress');
const headers = () => ({ 'X-BondXS-Code': code.value.trim() });
const format = bytes => new Intl.NumberFormat(undefined, { style: 'unit', unit: 'byte', unitDisplay: 'short', notation: 'compact' }).format(bytes);

async function loadReceiver() {
  const receiver = await (await fetch('/api/receiver')).json();
  document.querySelector('#receiver-name').textContent = receiver.deviceName;
  document.querySelector('#receiver-id').textContent = `Device ID: ${receiver.deviceId}`;
  const pairing = await fetch('/api/local/pairing');
  if (pairing.ok) {
    const local = await pairing.json();
    document.querySelector('#pairing-code').textContent = local.accessCode;
    document.querySelector('#lan-address').textContent = local.lanAddress
      ? `Manual address: http://${local.lanAddress}:5077`
      : 'Use ipconfig in Command Prompt to find this PC’s IPv4 address.';
    document.querySelector('#pairing-qr').src = '/api/local/qr';
    document.querySelector('#local-code').hidden = false;
  } else document.querySelector('#remote-help').hidden = false;
}

async function refresh() {
  const response = await fetch('/api/files', { headers: headers() });
  if (!response.ok) throw new Error((await response.json()).error || 'Could not load files.');
  const files = await response.json();
  list.replaceChildren(...(files.length ? files.map(file => {
    const item = document.createElement('li'); const link = document.createElement('a');
    link.textContent = file.name; link.href = `/api/download/${encodeURIComponent(file.name)}`;
    link.onclick = async event => { event.preventDefault(); const result = await fetch(link.href, { headers: headers() }); if (!result.ok) return show('Download authorization failed.'); const blob = await result.blob(); const url = URL.createObjectURL(blob); const a = Object.assign(document.createElement('a'), { href: url, download: file.name }); a.click(); URL.revokeObjectURL(url); };
    item.append(link, document.createTextNode(` — ${format(file.size)}`)); return item;
  }) : [Object.assign(document.createElement('li'), { textContent: 'No files received yet.' })]));
  upload.disabled = reload.disabled = false; show('Connected.');
}
function show(message) { status.textContent = message; }
document.querySelector('#refresh').onclick = () => refresh().catch(error => show(error.message));
reload.onclick = () => refresh().catch(error => show(error.message));
upload.onclick = () => {
  const files = document.querySelector('#files').files; if (!files.length) return show('Choose one or more files first.');
  const data = new FormData(); [...files].forEach(file => data.append('files', file));
  const request = new XMLHttpRequest(); request.open('POST', '/api/upload'); Object.entries(headers()).forEach(([key, value]) => request.setRequestHeader(key, value));
  request.upload.onprogress = event => { progress.hidden = false; progress.value = event.lengthComputable ? event.loaded / event.total * 100 : 0; };
  request.onload = () => { progress.hidden = true; if (request.status >= 200 && request.status < 300) { show('Upload complete.'); refresh(); } else show('Upload failed: ' + request.responseText); };
  request.onerror = () => { progress.hidden = true; show('Network error while uploading.'); }; request.send(data);
};
loadReceiver().then(async () => {
  const sharedCode = new URLSearchParams(location.search).get('code');
  if (sharedCode) {
    code.value = sharedCode;
    await refresh().catch(error => show(error.message));
  }
}).catch(() => { document.querySelector('#receiver-name').textContent = 'Receiver details unavailable.'; });
