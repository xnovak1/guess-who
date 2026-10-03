export interface WikipediaArticleRef {
  readonly language: string;
  /** Canonical title, with underscores. */
  readonly title: string;
}

const HOST = /^(?<language>[a-z]{2,3}(?:-[a-z]{2,8})?|simple)(?:\.m)?\.wikipedia\.org$/;

/**
 * Reads the language and title from a Wikipedia article link, like the backend does; `null` when the text
 * is not such a link. Only used to preview the article and suggest a name; the backend validates again.
 */
export function parseWikipediaUrl(text: string): WikipediaArticleRef | null {
  let url: URL;
  try {
    url = new URL(text.trim());
  } catch {
    return null;
  }

  const language = HOST.exec(url.hostname.toLowerCase())?.groups?.['language'];
  if (!['http:', 'https:'].includes(url.protocol) || !language || language === 'www') {
    return null;
  }

  let raw: string | null = null;
  if (url.pathname.startsWith('/wiki/')) {
    raw = url.pathname.slice('/wiki/'.length);
  } else if (url.pathname === '/w/index.php') {
    raw = url.searchParams.get('title');
  }

  let title: string;
  try {
    title = decodeURIComponent(raw ?? '')
      .trim()
      .replace(/[\s_]+/g, '_');
  } catch {
    return null;
  }

  return title && !/[#<>[\]|{}]/.test(title) ? { language, title } : null;
}

/** The title as readers see it, without a disambiguation suffix: `Prince_(musician)` is "Prince". */
export function suggestedName(article: WikipediaArticleRef): string {
  return article.title
    .replace(/_/g, ' ')
    .replace(/\s*\([^()]*\)$/, '')
    .trim();
}
