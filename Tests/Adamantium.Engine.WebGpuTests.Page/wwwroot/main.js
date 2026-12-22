import { dotnet } from './_framework/dotnet.js';

const report = (name, text) => fetch(`/report/${name}`, { method: 'POST', body: text });

try {
    await dotnet.run();
} catch (error) {
    await report('Page', `${error?.stack ?? error}`);
} finally {
    await report('End', '');
}
