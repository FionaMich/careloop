// A demo is a list of voiced scenes; each scene lasts as long as its narration plus a short pause.
export type TimelineScene = {id: string; text: string; audio: string | null; duration: number; words: {word: string; start: number; end: number}[]};
export type Timeline = {name: string; format: 'long'; scenes: TimelineScene[]};

export const FPS = 30;
export const PAUSE = 0.6;
// One quiet second before the first word: players clip a word that starts at 0:00.
export const LEAD = FPS;
export const sceneFrames = (s: TimelineScene) => Math.ceil((s.duration + (s.audio ? PAUSE : 0)) * FPS);
export const totalFrames = (t: Timeline) => LEAD + t.scenes.reduce((n, s) => n + sceneFrames(s), 0);
