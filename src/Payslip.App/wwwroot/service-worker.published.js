// Caution! Be sure you understand the caveats before publishing an application with
// offline support. See https://aka.ms/blazor-offline-considerations

self.importScripts('./service-worker-assets.js');
self.addEventListener('install', event => event.waitUntil(onInstall(event)));
self.addEventListener('activate', event => event.waitUntil(onActivate(event)));
self.addEventListener('fetch', event => event.respondWith(onFetch(event)));

const cacheNamePrefix = 'offline-cache-';
const cacheName = `${cacheNamePrefix}${self.assetsManifest.version}`;
const offlineAssetsInclude = [ /\.dll$/, /\.pdb$/, /\.wasm/, /\.html/, /\.js$/, /\.json$/, /\.css$/, /\.woff2?$/, /\.png$/, /\.jpe?g$/, /\.gif$/, /\.ico$/, /\.blat$/, /\.dat$/, /\.webmanifest$/ ];
// The payslip reader is 12 MB, so it is downloaded only when someone uses it, and kept from then on.
const offlineAssetsExclude = [ /^service-worker\.js$/, /^lib\// ];

const readerCacheName = 'reader';

const baseUrl = new URL('./', self.location);
const manifestUrlList = self.assetsManifest.assets.map(asset => new URL(asset.url, baseUrl).href);
// Kept under its hash, so an update of the app does not download the same files again.
const readerFiles = new Map(self.assetsManifest.assets.filter(asset => asset.url.startsWith('lib/'))
    .map(asset => [new URL(asset.url, baseUrl).href, { key: new URL(`${asset.url}?${asset.hash}`, baseUrl).href, integrity: asset.hash }]));

async function onInstall(event) {
    console.info('Service worker: Install');
    // Do not wait for every tab to close, or phones keep showing the old version.
    self.skipWaiting();

    // Fetch and cache all matching items from the assets manifest
    const assetsRequests = self.assetsManifest.assets
        .filter(asset => offlineAssetsInclude.some(pattern => pattern.test(asset.url)))
        .filter(asset => !offlineAssetsExclude.some(pattern => pattern.test(asset.url)))
        .map(asset => new Request(asset.url, { integrity: asset.hash, cache: 'no-cache' }));
    await caches.open(cacheName).then(cache => cache.addAll(assetsRequests));
}

async function onActivate(event) {
    console.info('Service worker: Activate');
    // Also for the page that is open on the first visit, so a reader used now works offline later.
    await self.clients.claim();
}

// The old version stays until the app is opened again, because a page of it may still be loading its files.
async function deleteOldVersions() {
    if (self.registration.installing || self.registration.waiting) return;
    for (const key of await caches.keys())
        if (key.startsWith(cacheNamePrefix) && key !== cacheName) await caches.delete(key);
    const reader = await caches.open(readerCacheName), wanted = [...readerFiles.values()].map(file => file.key);
    for (const file of await reader.keys())
        if (!wanted.includes(file.url)) await reader.delete(file);
}

async function onFetch(event) {
    // The app needs nothing from outside. The page's security policy says the same, but it does not reach the threads that read a PDF or a photo.
    if (new URL(event.request.url).origin !== self.location.origin) return Response.error();
    if (event.request.method !== 'GET') return fetch(event.request);
    const readerFile = readerFiles.get(event.request.url);
    if (readerFile) return fetchReader(event, readerFile);

    // For all navigation requests, try to serve index.html from cache,
    // unless that request is for an offline resource.
    // If you need some URLs to be server-rendered, edit the following check to exclude those URLs
    const shouldServeIndexHtml = event.request.mode === 'navigate'
        && !manifestUrlList.some(url => url === event.request.url);
    if (shouldServeIndexHtml) event.waitUntil(deleteOldVersions());

    const request = shouldServeIndexHtml ? 'index.html' : event.request;
    const cache = await caches.open(cacheName);
    return await cache.match(request) || await caches.match(request) || fetch(event.request);
}

async function fetchReader(event, { key, integrity }) {
    const cache = await caches.open(readerCacheName);
    const saved = await cache.match(key);
    if (saved) return saved;
    // With its hash, because it is kept for good: a file that was changed or cut on the way must not stay.
    const response = await fetch(event.request.url, { cache: 'no-cache', integrity });
    // A full phone only means that it is downloaded again next time.
    if (response.ok) event.waitUntil(cache.put(key, response.clone()).catch(() => { }));
    return response;
}
