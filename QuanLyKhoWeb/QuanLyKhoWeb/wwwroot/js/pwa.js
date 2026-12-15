(() => {
    'use strict';

    if (window.isSecureContext && 'serviceWorker' in navigator) {
        navigator.serviceWorker.register(document.currentScript.dataset.worker)
            .catch(error => console.warn('Không thể đăng ký ứng dụng kho:', error));
    }

    const ios = /iPhone|iPad|iPod/i.test(navigator.userAgent) ||
        (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
    const android = /Android/i.test(navigator.userAgent);
    if (!ios && !android) return;

    const button = document.getElementById('pwaInstall');
    const guide = document.getElementById('pwaGuide');
    const standalone = window.matchMedia('(display-mode: standalone)');
    let installed = false;
    let installPrompt = null;

    function updateButton() {
        button.hidden = installed || standalone.matches || navigator.standalone === true;
    }

    updateButton();
    standalone.addEventListener('change', updateButton);
    window.addEventListener('appinstalled', () => {
        installed = true;
        installPrompt = null;
        updateButton();
    });
    window.addEventListener('beforeinstallprompt', event => {
        event.preventDefault();
        installPrompt = event;
    });

    document.getElementById('pwaIos').hidden = !ios;
    document.getElementById('pwaAndroid').hidden = !android;
    document.getElementById('pwaHttps').hidden = window.isSecureContext;
    guide.addEventListener('hidden.bs.modal', () => {
        const toggle = button.closest('.dropdown')?.querySelector('[data-bs-toggle="dropdown"]');
        (toggle || button).focus();
    });

    button.addEventListener('click', async () => {
        if (installPrompt) {
            // Chrome chỉ cho dùng mỗi sự kiện một lần, ngay trong thao tác của người dùng.
            const current = installPrompt;
            installPrompt = null;
            try {
                await current.prompt();
                return;
            } catch {
                // Nếu trình duyệt không mở được hộp cài đặt, hướng dẫn qua menu.
            }
        }
        bootstrap.Modal.getOrCreateInstance(guide).show();
    });
})();
