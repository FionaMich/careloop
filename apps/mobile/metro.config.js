const { getDefaultConfig } = require('expo/metro-config');
const path = require('node:path');

const config = getDefaultConfig(__dirname);
// The design tokens live outside this package; Metro only bundles what it watches.
config.watchFolders = [path.resolve(__dirname, '../design-tokens')];

module.exports = config;
