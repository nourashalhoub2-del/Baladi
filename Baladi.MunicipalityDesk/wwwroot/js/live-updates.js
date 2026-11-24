(() => {
    const banner = document.getElementById('live-update-banner');
    if (!banner) return;
    let socket, stopped = false, retry;
    const separator = String.fromCharCode(30);
    const connect = async () => {
        try {
            const response = await fetch('/updates/negotiate?negotiateVersion=1', { method: 'POST', credentials: 'same-origin' });
            if (!response.ok) throw new Error('Negotiation unavailable');
            const connection = await response.json();
            if (!connection.connectionToken) throw new Error('No connection token');
            const url = new URL('/updates', location.href);
            url.protocol = location.protocol === 'https:' ? 'wss:' : 'ws:';
            url.searchParams.set('id', connection.connectionToken);
            socket = new WebSocket(url);
            let buffer = '';
            socket.onopen = () => socket.send(JSON.stringify({ protocol: 'json', version: 1 }) + separator);
            socket.onmessage = event => {
                buffer += event.data;
                const frames = buffer.split(separator); buffer = frames.pop();
                for (const frame of frames) {
                    if (!frame) continue;
                    try {
                        const message = JSON.parse(frame);
                        if (message.type === 1 && message.target === 'StateChanged') banner.hidden = false;
                        if (message.type === 6) socket.send(JSON.stringify({ type: 6 }) + separator);
                        if (message.error || message.type === 7) socket.close();
                    } catch { socket.close(); }
                }
            };
            socket.onclose = () => { if (!stopped) retry = setTimeout(connect, 5000); };
            socket.onerror = () => socket.close();
        } catch { if (!stopped) retry = setTimeout(connect, 5000); }
    };
    window.addEventListener('pagehide', () => { stopped = true; clearTimeout(retry); socket?.close(); });
    window.addEventListener('pageshow', event => { if (event.persisted) { stopped = false; connect(); } });
    connect();
})();
