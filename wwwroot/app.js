window.scrollChatToBottom = function () {
    const chatBox = document.getElementById("chatBox");

    if (chatBox) {
        chatBox.scrollTop = chatBox.scrollHeight;
    }
};

window.getChatScrollTop = function () {
    const chatBox = document.getElementById("chatBox");
    return chatBox ? Math.floor(chatBox.scrollTop) : 0;
};

window.getChatScrollHeight = function () {
    const chatBox = document.getElementById("chatBox");
    return chatBox ? Math.floor(chatBox.scrollHeight) : 0;
};

window.restoreChatScrollPosition = function (oldScrollHeight) {
    const chatBox = document.getElementById("chatBox");

    if (!chatBox) return;

    const newScrollHeight = chatBox.scrollHeight;
    chatBox.scrollTop = newScrollHeight - oldScrollHeight;
};

window.scrollToMessage = function (id) {
    const el = document.getElementById(id);

    if (!el) return;

    el.scrollIntoView({ behavior: "smooth", block: "center" });
    el.classList.add("highlight-message");

    setTimeout(() => {
        el.classList.remove("highlight-message");
    }, 1600);
};

let idleTimer;

window.startIdleWatcher = function (dotnetHelper) {
    function resetTimer() {
        dotnetHelper.invokeMethodAsync("SetUserOnline");

        clearTimeout(idleTimer);

        idleTimer = setTimeout(function () {
            dotnetHelper.invokeMethodAsync("SetUserAway");
        }, 5 * 60 * 1000);
    }

    window.addEventListener("mousemove", resetTimer);
    window.addEventListener("keydown", resetTimer);
    window.addEventListener("click", resetTimer);

    resetTimer();
};

window.requestChatNotificationPermission = async function () {
    if (!("Notification" in window)) return;

    if (Notification.permission !== "granted") {
        await Notification.requestPermission();
    }
};

window.showChatNotification = function (title, message) {
    if (!("Notification" in window)) return;

    if (Notification.permission === "granted" && document.hidden) {
        new Notification(title, {
            body: message,
            icon: "/favicon.png"
        });
    }
};
