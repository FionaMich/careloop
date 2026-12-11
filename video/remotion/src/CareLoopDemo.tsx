import React from 'react';
import {AbsoluteFill, Audio, Easing, Img, interpolate, Sequence, spring, staticFile, useCurrentFrame, useVideoConfig} from 'remotion';
import {fonts} from './fonts';
import {sizes, Visual, visuals} from './scenes';
import {LEAD, sceneFrames, Timeline, TimelineScene} from './timing';

// CareLoop's own palette: "ink and coral" from apps/design-tokens.
const C = {paper: '#0F1324', deep: '#080B18', text: '#F3F2EC', muted: '#AEB3C7', coral: '#F0795F', line: '#2A3050'};
const W = 1920, H = 1080;
const EXPO = Easing.bezier(0.23, 1, 0.32, 1);
// The picture area: below the brand line, above the caption.
const STAGE = {x: 120, y: 96, w: 1680, h: 760};

const Backdrop: React.FC = () => (
	<>
		<AbsoluteFill style={{background: `radial-gradient(ellipse 70% 60% at 50% 40%, #1A2040 0%, ${C.paper} 45%, ${C.deep} 100%)`}} />
		<AbsoluteFill style={{opacity: 0.25, backgroundImage: `radial-gradient(${C.line} 1.4px, transparent 1.6px)`, backgroundSize: '40px 40px'}} />
	</>
);

// Top line: product, phase, and the synthetic-data notice on every frame.
const Brand: React.FC<{f: number}> = ({f}) => {
	const t = interpolate(f, [0, 20], [0, 1], {extrapolateRight: 'clamp', easing: EXPO});
	return (
		<div style={{position: 'absolute', left: STAGE.x, right: STAGE.x, top: 34, display: 'flex', justifyContent: 'space-between', alignItems: 'center', opacity: t, fontFamily: fonts.body, fontSize: 22, color: C.muted}}>
			<div style={{display: 'flex', alignItems: 'center', gap: 14}}>
				<div style={{width: 14, height: 14, borderRadius: 4, background: C.coral}} />
				<span style={{fontFamily: fonts.heading, fontWeight: 800, fontSize: 26, color: C.text, letterSpacing: -0.5}}>CareLoop</span>
				<span>v1 demo</span>
			</div>
			<span style={{padding: '4px 14px', borderRadius: 999, border: `1.5px solid ${C.line}`, color: C.text}}>Synthetic data only</span>
		</div>
	);
};

// The caption under the picture: the scene's on-screen text, word by word, with a coral marker.
const Caption: React.FC<{text: string; f: number}> = ({text, f}) => (
	<div style={{position: 'absolute', left: STAGE.x, top: STAGE.y + STAGE.h + 44, display: 'flex', alignItems: 'center', gap: 22}}>
		<div style={{width: 8, height: 54, borderRadius: 4, background: C.coral, transform: `scaleY(${interpolate(f, [0, 14], [0, 1], {extrapolateRight: 'clamp', easing: EXPO})})`}} />
		<div style={{fontFamily: fonts.heading, fontWeight: 700, fontSize: 50, lineHeight: 1.05, color: C.text, letterSpacing: -1}}>
			{text.split(' ').map((w, i) => {
				const t = interpolate(f - i * 2.5, [0, 16], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: EXPO});
				return <span key={i} style={{display: 'inline-block', marginRight: '0.26em', opacity: t, transform: `translateY(${(1 - t) * 0.4}em)`, filter: `blur(${(1 - t) * 6}px)`}}>{w}</span>;
			})}
		</div>
	</div>
);

// A screenshot in a window frame. Wide pictures fit the stage and zoom in a little; tall ones fill the width and pan down.
const Shot: React.FC<{src: string; move?: 'pan' | 'zoom'; bare?: boolean; f: number; n: number}> = ({src, move = 'zoom', bare, f, n}) => {
	const [iw, ih] = sizes[src];
	const bar = bare ? 0 : 44; // terminal screenshots bring their own title bar
	const inner = {w: STAGE.w, h: STAGE.h - bar};
	const fit = Math.min(inner.w / iw, inner.h / ih);
	const cover = inner.w / iw;
	const scale = move === 'pan' ? cover : fit;
	const w = iw * scale, h = ih * scale;
	const frameW = move === 'pan' ? inner.w : Math.min(inner.w, Math.round(w));
	const frameH = move === 'pan' ? inner.h : Math.round(h);
	const x = STAGE.x + (STAGE.w - frameW) / 2;
	const y = STAGE.y + (STAGE.h - frameH - bar) / 2;
	const p = interpolate(f, [0, n], [0, 1], {extrapolateRight: 'clamp', easing: Easing.inOut(Easing.quad)});
	const zoom = move === 'zoom' ? 1 + 0.03 * p : 1;
	const panY = move === 'pan' ? -(h - inner.h) * p : 0;
	const enter = spring({frame: f, fps: 30, config: {damping: 16, stiffness: 120}});
	return (
		<div style={{position: 'absolute', left: x, top: y, width: frameW, height: frameH + bar, borderRadius: 18, overflow: 'hidden', background: '#FFFFFF', boxShadow: '0 30px 80px rgba(0,0,0,0.55), 0 0 0 1.5px rgba(255,255,255,0.08)', opacity: Math.min(1, enter * 1.4), transform: `translateY(${(1 - enter) * 40}px) scale(${(0.96 + 0.04 * enter) * zoom})`}}>
			{!bare && <div style={{height: bar, background: '#E9E9EF', display: 'flex', alignItems: 'center', gap: 9, padding: '0 18px'}}>
				{['#FF5F57', '#FEBC2E', '#28C840'].map((c) => <div key={c} style={{width: 13, height: 13, borderRadius: 7, background: c}} />)}
			</div>}
			<div style={{position: 'relative', width: frameW, height: frameH, overflow: 'hidden'}}>
				<Img src={staticFile(`careloop/${src}.jpg`)} style={{position: 'absolute', left: 0, top: 0, width: w, height: h, transform: `translateY(${panY}px)`}} />
			</div>
		</div>
	);
};

// Three phone screens, each arriving a beat after the last.
const Phones: React.FC<{srcs: string[]; f: number}> = ({srcs, f}) => {
	const h = STAGE.h - 20, w = Math.round(h * 780 / 1688), gap = 60;
	const x0 = STAGE.x + (STAGE.w - (w * 3 + gap * 2)) / 2;
	return (
		<>
			{srcs.map((s, i) => {
				const t = spring({frame: f - i * 8, fps: 30, config: {damping: 16, stiffness: 110}});
				return <Img key={s} src={staticFile(`careloop/${s}.jpg`)} style={{position: 'absolute', left: x0 + i * (w + gap), top: STAGE.y + 10, width: w, height: h, borderRadius: 34, boxShadow: '0 30px 80px rgba(0,0,0,0.55), 0 0 0 1.5px rgba(255,255,255,0.1)', opacity: Math.min(1, t * 1.4), transform: `translateY(${(1 - t) * 60}px)`}} />;
			})}
		</>
	);
};

const Term: React.FC<{title: string; lines: string[]; f: number}> = ({title, lines, f}) => {
	const enter = spring({frame: f, fps: 30, config: {damping: 16, stiffness: 120}});
	const shown = Math.floor(interpolate(f, [10, 10 + lines.length * 2.5], [0, lines.length], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}));
	const w = 1480, x = STAGE.x + (STAGE.w - w) / 2;
	return (
		<div style={{position: 'absolute', left: x, top: STAGE.y + 10, width: w, borderRadius: 18, overflow: 'hidden', background: '#161B22', boxShadow: '0 30px 80px rgba(0,0,0,0.55), 0 0 0 1.5px rgba(255,255,255,0.08)', opacity: Math.min(1, enter * 1.4), transform: `translateY(${(1 - enter) * 40}px)`}}>
			<div style={{height: 44, background: '#21262D', display: 'flex', alignItems: 'center', gap: 9, padding: '0 18px', fontFamily: fonts.mono, fontSize: 18, color: '#C9D1D9'}}>
				{['#FF5F57', '#FEBC2E', '#28C840'].map((c) => <div key={c} style={{width: 13, height: 13, borderRadius: 7, background: c}} />)}
				<span style={{marginLeft: 10}}>{title}</span>
			</div>
			<pre style={{margin: 0, padding: '22px 28px', fontFamily: fonts.mono, fontSize: 23, lineHeight: 1.45, color: '#E6EDF3', whiteSpace: 'pre'}}>
				{lines.slice(0, shown).map((l, i) => <div key={i} style={{color: l.startsWith('$') ? '#79C0FF' : /Synced|Healthy|Running|True/.test(l) ? '#E6EDF3' : '#E6EDF3'}}>{l.startsWith('$') ? l : l}</div>)}
				{shown < lines.length && <span style={{display: 'inline-block', width: 12, height: 26, background: C.coral, verticalAlign: 'text-bottom'}} />}
			</pre>
		</div>
	);
};

const Card: React.FC<{title: string; sub: string; f: number; big: boolean}> = ({title, sub, f, big}) => {
	const t = spring({frame: f, fps: 30, config: {damping: 14, stiffness: 90}});
	const line = interpolate(f, [8, 34], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: EXPO});
	return (
		<AbsoluteFill style={{justifyContent: 'center', alignItems: 'center', textAlign: 'center'}}>
			<div style={{fontFamily: fonts.heading, fontWeight: 800, fontSize: big ? 150 : 72, color: C.text, letterSpacing: -4, opacity: t, transform: `translateY(${(1 - t) * 40}px)`}}>{title}</div>
			<div style={{width: 220 * line, height: 8, borderRadius: 4, background: C.coral, margin: '28px 0'}} />
			<div style={{fontFamily: fonts.body, fontSize: 36, color: C.muted, opacity: interpolate(f, [16, 40], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'})}}>{sub}</div>
		</AbsoluteFill>
	);
};

const Scene: React.FC<{scene: TimelineScene; n: number}> = ({scene, n}) => {
	const f = useCurrentFrame();
	const v: Visual = visuals[scene.id];
	const fade = interpolate(f, [0, 10, n - 12, n], [0, 1, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	return (
		<AbsoluteFill style={{opacity: fade}}>
			{v.kind === 'title' && <Card title={v.title} sub={v.sub} f={f} big />}
			{v.kind === 'end' && <Card title={v.title} sub={v.sub} f={f} big={false} />}
			{v.kind === 'phones' && <Phones srcs={v.srcs} f={f} />}
			{v.kind === 'shot' && <Shot src={v.src} move={v.move} bare={v.bare} f={f} n={n} />}
			{v.kind === 'term' && <Term title={v.title} lines={v.lines} f={f} />}
			{(v.kind === 'shot' || v.kind === 'phones' || v.kind === 'term') && <Caption text={scene.text} f={f} />}
		</AbsoluteFill>
	);
};

export const CareLoopDemo: React.FC<{timeline: Timeline}> = ({timeline}) => {
	const f = useCurrentFrame();
	const {durationInFrames} = useVideoConfig();
	let at = LEAD;
	const tail = interpolate(f, [durationInFrames - 20, durationInFrames], [1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	return (
		<AbsoluteFill style={{width: W, height: H, opacity: tail}}>
			<Backdrop />
			{timeline.scenes.map((s, i) => {
				const n = sceneFrames(s);
				const from = at;
				at += n;
				return (
					<Sequence key={s.id} from={from} durationInFrames={n} layout="none">
						{s.audio && <Audio src={staticFile(s.audio)} />}
						{i > 0 && visuals[s.id].kind !== 'end' && <Audio src={staticFile('sfx/whoosh.wav')} volume={0.12} />}
						<Scene scene={s} n={n} />
					</Sequence>
				);
			})}
			<Brand f={f} />
		</AbsoluteFill>
	);
};
