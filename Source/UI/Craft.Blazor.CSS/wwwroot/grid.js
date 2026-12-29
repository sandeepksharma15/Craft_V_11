export async function download(name, type, stream) {
    const blob = new Blob([await stream.arrayBuffer()], { type });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 30000);
}
