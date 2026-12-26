// The page's half of WebAudioOutput. A worklet plays, on the browser's audio thread, the samples it was sent, and tells
// every few milliseconds how far it got; .NET answers with more.
const processor = `
const Quanta = 4;

registerProcessor('adamantium-pulsar', class extends AudioWorkletProcessor {
    constructor() {
        super();
        this.parts = [];
        this.at = 0;
        this.played = 0;
        this.isDry = false;
        this.quantum = 0;
        this.port.onmessage = ({ data }) => this.parts.push(data);
    }

    process(_, [output]) {
        const channels = output.length;
        const frames = output[0].length;
        for (let frame = 0; frame < frames; frame++) {
            const part = this.parts[0];
            if (part === undefined) {
                // Before the first part came it was not left without any.
                this.isDry = this.played > 0;
                break;
            }

            for (let channel = 0; channel < channels; channel++) {
                output[channel][frame] = part[this.at++];
            }

            this.played++;
            if (this.at === part.length) {
                this.parts.shift();
                this.at = 0;
            }
        }

        if (++this.quantum % Quanta === 0) {
            this.port.postMessage([this.played, this.isDry]);
            this.isDry = false;
        }

        return true;
    }
});`;

// Until the user presses something on the page, a browser keeps its sound suspended.
const presses = ['pointerdown', 'pointerup', 'keydown'];

export async function open(sampleRate, channels, stateChanged, played) {
    const context = new AudioContext({ sampleRate });
    let node;
    try {
        await context.audioWorklet.addModule('data:text/javascript;base64,' + btoa(processor));
        node = new AudioWorkletNode(context, 'adamantium-pulsar',
            { numberOfInputs: 0, outputChannelCount: [channels] });
    } catch (error) {
        context.close();
        throw error;
    }

    node.connect(context.destination);
    node.port.onmessage = ({ data }) => played(data[0], data[1]);

    const player = { context, node, resume: () => context.resume() };
    context.onstatechange = () => {
        listen(player, context.state !== 'running');
        stateChanged(context.state === 'running');
    };
    listen(player, context.state !== 'running');
    stateChanged(context.state === 'running');
    return player;
}

export function give(player, samples) {
    const bytes = samples.slice();
    const floats = new Float32Array(bytes.buffer, bytes.byteOffset, bytes.byteLength / 4);
    player.node.port.postMessage(floats, [floats.buffer]);
}

export function close(player) {
    listen(player, false);
    player.context.onstatechange = null;
    player.node.port.onmessage = null;
    player.node.disconnect();
    player.context.close();
}

function listen(player, isSuspended) {
    for (const press of presses) {
        removeEventListener(press, player.resume, true);
        if (isSuspended) {
            addEventListener(press, player.resume, true);
        }
    }
}
