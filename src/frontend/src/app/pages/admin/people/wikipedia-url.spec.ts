import { parseWikipediaUrl, suggestedName } from './wikipedia-url';

describe('parseWikipediaUrl', () => {
  it.each([
    ['https://en.wikipedia.org/wiki/Marie_Curie', 'en', 'Marie_Curie'],
    [' https://en.m.wikipedia.org/wiki/Marie_Curie#Early_life ', 'en', 'Marie_Curie'],
    ['https://cs.wikipedia.org/wiki/Karel_%C4%8Capek', 'cs', 'Karel_Čapek'],
    [
      'https://en.wikipedia.org/w/index.php?title=Prince_(musician)&oldid=1',
      'en',
      'Prince_(musician)',
    ],
  ])('reads %s', (url, language, title) => {
    expect(parseWikipediaUrl(url)).toEqual({ language, title });
  });

  it.each([
    '',
    'Marie Curie',
    'https://en.wikipedia.org/',
    'https://www.wikipedia.org/wiki/Marie_Curie',
    'https://en.wikipedia.org.evil.example/wiki/Marie_Curie',
    'https://en.wikipedia.org/wiki/Marie%7CCurie',
  ])('rejects %j', (url) => {
    expect(parseWikipediaUrl(url)).toBeNull();
  });
});

describe('suggestedName', () => {
  it('drops underscores and the disambiguation suffix', () => {
    expect(suggestedName({ language: 'en', title: 'Prince_(musician)' })).toBe('Prince');
    expect(suggestedName({ language: 'en', title: 'Marie_Curie' })).toBe('Marie Curie');
  });
});
