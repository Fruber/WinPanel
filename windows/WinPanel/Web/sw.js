/* Service worker del pannello web: serve solo a rendere la webapp installabile ("Installa app").
 * Nessuna cache: i dati arrivano sempre dal PC. */
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (e) => e.waitUntil(self.clients.claim()));
self.addEventListener('fetch', (e) => {
  if (e.request.method !== 'GET') return;
  e.respondWith(fetch(e.request));
});
