// Listens for "timetable published" messages over a WebSocket and shows a notice.
(function () {
    if (!window.signalR) return;

    var connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/timetable", { transport: signalR.HttpTransportType.WebSockets, skipNegotiation: true })
        .withAutomaticReconnect()
        .build();

    connection.on("timetablePublished", function (version, name) {
        var box = document.getElementById("live-notice");
        if (!box) return;
        // textContent (not innerHTML): the timetable name can never run as code
        box.querySelector("[data-text]").textContent =
            "New timetable published: " + name + " (version " + version + ").";
        box.classList.remove("d-none");
    });

    connection.start().catch(function (err) { console.warn("Live notifications unavailable:", err); });
})();
