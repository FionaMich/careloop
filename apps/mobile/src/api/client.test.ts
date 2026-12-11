import { resolveApiUrl, signInError } from './client';

describe('resolveApiUrl', () => {
  it('swaps localhost for the Metro host on a phone', () => {
    expect(resolveApiUrl('http://localhost:8080', '192.168.100.31:8081', 'android')).toBe('http://192.168.100.31:8080');
  });
  it('keeps a real address and keeps localhost on the web', () => {
    expect(resolveApiUrl('https://gateway.example.test/', '192.168.100.31:8081', 'ios')).toBe('https://gateway.example.test');
    expect(resolveApiUrl('http://localhost:8080', 'localhost:8081', 'web')).toBe('http://localhost:8080');
  });
});

describe('signInError', () => {
  it('says the services are not ready when the gateway answers 502', () => {
    expect(signInError(new Error('HTTP 502'))).toMatch(/still starting up.*\(gateway HTTP 502\)/);
  });
  it('says the gateway is unreachable only when the request never got an answer', () => {
    expect(signInError(new TypeError('Network request failed'))).toMatch(/^Cannot reach the CareLoop gateway at /);
  });
  it('reads the browser wordings for the same failure, so the web preview never shows a raw "Failed to fetch"', () => {
    expect(signInError(new TypeError('Failed to fetch'))).toMatch(/^Cannot reach/);
    expect(signInError(new TypeError('Load failed'))).toMatch(/^Cannot reach/);
  });
  it('passes a domain message through', () => {
    expect(signInError(new Error('That is not a patient id.'))).toBe('That is not a patient id.');
  });
});
