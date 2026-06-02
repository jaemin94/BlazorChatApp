window.getChatScrollTop = function () {
    const box = document.getElementById("chatBox");
    return box ? box.scrollTop : 0;
};

window.getChatScrollHeight = function () {
    const box = document.getElementById("chatBox");
    return box ? box.scrollHeight : 0;
};

window.restoreChatScrollPosition = function (oldScrollHeight) {
    const box = document.getElementById("chatBox");
    if (!box) return;

    const newScrollHeight = box.scrollHeight;
    box.scrollTop = newScrollHeight - oldScrollHeight;
};

window.scrollChatToBottom = function () {
    const box = document.getElementById("chatBox");
    if (!box) return;

    box.scrollTop = box.scrollHeight;
};

window.scrollToMessage = function (id) {
    const el = document.getElementById(id);
    if (!el) return;

    el.scrollIntoView({ behavior: "smooth", block: "center" });
    el.classList.add("highlight-message");

    setTimeout(() => {
        el.classList.remove("highlight-message");
    }, 1800);
};

window.requestChatNotificationPermission = async function () {
    if (!("Notification" in window)) return;

    if (Notification.permission === "default") {
        await Notification.requestPermission();
    }
};

window.showChatNotification = function (title, message) {
    if (!("Notification" in window)) return;
    if (Notification.permission !== "granted") return;
    if (document.visibilityState === "visible") return;

    new Notification(title, {
        body: message,
        icon: "/favicon.png"
    });
};

window.startIdleWatcher = function (dotNetRef) {
    if (window.__chatIdleWatcherStarted) return;
    window.__chatIdleWatcherStarted = true;

    let idleTimer = null;
    let isAway = false;

    const setOnline = () => {
        clearTimeout(idleTimer);

        if (isAway) {
            isAway = false;
            dotNetRef.invokeMethodAsync("SetUserOnline");
        }

        idleTimer = setTimeout(() => {
            isAway = true;
            dotNetRef.invokeMethodAsync("SetUserAway");
        }, 5 * 60 * 1000);
    };

    ["mousemove", "keydown", "click", "scroll", "touchstart"].forEach(eventName => {
        window.addEventListener(eventName, setOnline, { passive: true });
    });

    setOnline();
};
