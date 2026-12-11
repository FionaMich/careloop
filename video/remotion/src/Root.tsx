import React from 'react';
import {Composition} from 'remotion';
import {CareLoopDemo} from './CareLoopDemo';
import timeline from './timeline.json';
import {FPS, Timeline, totalFrames} from './timing';

export const RemotionRoot: React.FC = () => (
	<Composition id="CareLoopDemo" component={CareLoopDemo} durationInFrames={totalFrames(timeline as Timeline)} fps={FPS} width={1920} height={1080} defaultProps={{timeline: timeline as Timeline}} />
);
