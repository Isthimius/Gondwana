window.mazeChase = (() => {
    let receiver;
    const blur = () => receiver?.invokeMethodAsync("LostFocus");
    const visibility = () => { if (document.hidden) blur(); };
    return {
        watch(callback) {
            receiver = callback;
            window.addEventListener("blur", blur);
            document.addEventListener("visibilitychange", visibility);
        },
        stop() {
            receiver = null;
            window.removeEventListener("blur", blur);
            document.removeEventListener("visibilitychange", visibility);
        }
    };
})();
