import { resolveApiUrl } from './client';

describe('resolveApiUrl', () => {
  it('swaps localhost for the Metro host on a phone', () => {
    expect(resolveApiUrl('http://localhost:8080', '192.168.100.31:8081', 'android')).toBe('http://192.168.100.31:8080');
  });
  it('keeps a real address and keeps localhost on the web', () => {
    expect(resolveApiUrl('https://gateway.example.test/', '192.168.100.31:8081', 'ios')).toBe('https://gateway.example.test');
    expect(resolveApiUrl('http://localhost:8080', 'localhost:8081', 'web')).toBe('http://localhost:8080');
  });
});
