import {loadFont} from '@remotion/fonts';
import {staticFile} from 'remotion';

export const fonts = {heading: 'Bricolage Grotesque', body: 'Atkinson Hyperlegible', mono: 'IBM Plex Mono'};

loadFont({family: fonts.heading, url: staticFile('fonts/BricolageGrotesque.ttf'), weight: '200 800'});
loadFont({family: fonts.body, url: staticFile('fonts/AtkinsonHyperlegible-Regular.ttf'), weight: '400'});
loadFont({family: fonts.body, url: staticFile('fonts/AtkinsonHyperlegible-Bold.ttf'), weight: '700'});
loadFont({family: fonts.mono, url: staticFile('fonts/IBMPlexMono-Medium.ttf'), weight: '500'});
