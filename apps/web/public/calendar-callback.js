(() => {
  const params = new URLSearchParams(location.search);
  const fragment = location.hash;
  history.replaceState(null, '', location.pathname);
  const state = params.get('state');
  const provider = location.pathname === '/calendar-google.html' ? 'google' : 'outlook';
  if (!state || !/^[a-zA-Z0-9_-]{43}$/.test(state) || params.getAll('state').length !== 1) return;
  const channel = new BroadcastChannel('craftos.calendar.' + state);
  const code = !fragment && !params.has('error') && params.getAll('code').length === 1 ? params.get('code') : null;
  channel.postMessage({ provider, state, code });
  channel.close();
})();
