import { dotnet } from './_framework/dotnet.js';

const report = (name, text) => fetch(`/report/${name}`, { method: 'POST', body: text });
const canvas = document.querySelector('canvas');

globalThis.sizeCanvas = (width, height) => {
    canvas.width = width;
    canvas.height = height;
};

// The pixel in the lower right corner, as whoever looks at the canvas sees it.
globalThis.readLastPixel = () => {
    const copy = new OffscreenCanvas(1, 1).getContext('2d');
    copy.drawImage(canvas, 1 - canvas.width, 1 - canvas.height);
    return Array.from(copy.getImageData(0, 0, 1, 1).data);
};

try {
    await dotnet.run();
} catch (error) {
    await report('Page', `${error?.stack ?? error}`);
} finally {
    await report('End', '');
}
