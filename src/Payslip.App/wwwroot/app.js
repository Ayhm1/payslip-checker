// Browser features Blazor cannot reach by itself.
let installPrompt;
addEventListener('beforeinstallprompt', e => { e.preventDefault(); installPrompt = e; });

// Ask the browser not to clear saved shifts when the phone runs low on space.
navigator.storage?.persist?.();

window.app = {
    async install() {
        if (matchMedia('(display-mode: standalone)').matches) return 'installed';
        if (!installPrompt) return 'manual';
        installPrompt.prompt();
        const { outcome } = await installPrompt.userChoice;
        installPrompt = undefined;
        return outcome === 'accepted' ? 'installed' : 'dismissed';
    },
    download(name, text) {
        const url = URL.createObjectURL(new Blob([text], { type: 'application/json' }));
        const link = Object.assign(document.createElement('a'), { href: url, download: name });
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 10000);
    },
};
