// Browser-side helpers the web UI calls through JS interop.
window.cloudSync = {
    openTab(url) {
        window.open(url, "_blank", "noopener,noreferrer");
    },
    async download(fileName, content) {
        const blob = new Blob([await content.arrayBuffer()]);
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName;
        link.click();
        URL.revokeObjectURL(url);
    }
};
