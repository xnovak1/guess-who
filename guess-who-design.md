# Guess Who — UI Design Spec

Dark, modern, minimal UI for the daily famous-person guessing game. Mobile-first; the desktop layout keeps the same single centered column and turns bottom sheets into centered dialogs.

## Screens
| ID | Screen | Notes |
|---|---|---|
| 1a / 1b | Game (mobile / desktop) | "?" avatar, "Who is today's famous person?" headline + caption, question input + Ask, history list (newest first). Before the first question a "How to play" card (ask, guess the name, one person a day) stands in for the empty history; afterwards a "How to play" link in the caption opens the same rules in a dialog. Solved state: avatar shows the face photo + name, input becomes "See your stats". |
| 1c / 1d | Correct guess reveal | Modal over the dimmed game. Mobile: stacked. Desktop: photo left, name + stats + actions right. |
| 1e / 1f | Sign up | Mobile bottom sheet / desktop centered dialog (Esc or × closes). Username, password, repeat password. |
| 1g | My stats (mobile) | 4 stat cards, questions-to-solve distribution, last 14 days calendar. |
| 1h | Compare (mobile) | Period chips, percentile card with track, leaderboard with "You" row highlighted. |
| 1i | Desktop account | Left nav (Statistics, Profile, Change password, Log out) + My stats + Compared to others. |

## Color tokens
| Token | Value | Use |
|---|---|---|
| `bg-canvas` | `#0a0a0b` | Page / outer background |
| `bg-app` | `#111214` | App surface |
| `surface` | `#18191c` | Inputs, cards, avatar |
| `surface-raised` | `#16171a` | Modals, sheets |
| `surface-active` | `#1f2024` / `#26282c` | Active nav item, segmented selection, neutral pill |
| `border` | `#2a2c31` | Default 1px borders |
| `border-subtle` | `#1c1d21` / `#232428` | List dividers, card borders |
| `border-focus` | `#55585f` | Input focus |
| `bar-neutral` | `#3a3c42` | Chart bars, sheet handle |
| `text` | `#ededee` | Primary text |
| `text-muted` | `#9a9ca3` | Secondary text, labels |
| `text-faint` | `#7d8089` | Placeholders, meta (mono counts, ranks) |
| `accent` | `oklch(0.86 0.15 95)` (~`#e8d36a`) | Primary CTA (Ask, Share), highlights, "Correct", today, percentile |
| `accent-tint` | `oklch(0.86 0.15 95 / 0.1)`, border `/ 0.35` | Highlighted "You" row |
| `on-accent` | `#111214` | Text on accent |
| `yes` | `oklch(0.82 0.15 155)` on `/ 0.12` tint | "Yes" answer |
| `no` | `oklch(0.74 0.16 25)` on `/ 0.12` tint | "No" answer |
| `idk` | `#9a9ca3` on `#1f2024` | "Don't know" answer |
| `cal-solved` | `oklch(0.62 0.12 155)` | Calendar: solved |
| `cal-gave-up` | `oklch(0.58 0.15 25)` | Calendar: gave up |
| `overlay` | `rgba(5,5,6,.72)` + `blur(3px)` | Modal / sheet backdrop |

Secondary CTA (Sign up) uses inverted `#ededee` bg / `#111214` text; ghost buttons use a 1px `border` and `text`.

## Typography
- **Geist** (400/500/600): all UI. **Geist Mono** (400/500): counts, ranks, labels, placeholders.
- Scale: wordmark 18/600 (the "?" in accent) · game headline 26 (mobile) / 32 (desktop) /600 · modal name 28 (mobile) / 36 (desktop) /600, -0.02 to -0.03em · stat numbers 28–30/600 · percentile 40–48/600 · body/list 15 · labels 13–14 · meta 11–12.
- Section eyebrow ("CORRECT"): Geist Mono 11/500, letter-spacing .14em, accent.

## Spacing, radius, elevation
- Mobile padding 20px; desktop header 64px tall, 32px side padding; content column max-width 520px.
- Vertical rhythm: 22px between blocks; list rows 13px vertical padding.
- Radius: inputs/buttons 12 · cards 14–16 · modals 24 · bottom sheet 28 (top) · pills/chips 999 · calendar cells 7.
- Hit targets ≥ 44px (inputs/buttons 48px on mobile).
- Elevation: frames/modals `0 30px 80px rgba(0,0,0,.5–.6)`. Avatar ring: `0 0 0 8–10px #141518` (accent tint when solved).

## Components
- **Avatar**: 160px (mobile) / 190px (desktop) circle, `surface` fill, 1px border, a faint head-and-shoulders silhouette behind the "?" at weight 300. While an answer is pending the ring pulses in `accent-tint`. Revealed: face photo + accent border + accent ring. A soft accent radial glow sits behind the avatar on the game page.
- **Question input**: 48px field + accent "Ask" button; Enter submits.
- **Progress meter**: under the input, mono "Question N of M" and "K left" over a 4px track (`surface-active` track, `bar-neutral` fill); the fill and "left" turn accent at 5 or fewer left.
- **Starter questions**: before the first question, pill chips ("Are they a woman?", …) above the rules card; a tap asks the question.
- **Next-person countdown**: mono eyebrow "NEXT PERSON IN" + mono 28/500 `hh:mm:ss` to the next UTC midnight. Shown in the solved state and in the "Out of questions" card.
- **History row**: mono question number, question, answer badge right. The newest row has an accent number. Two badge styles: tinted **pill** (default) or **dot + label**.
- **Segmented control**: `surface` track, 3px inset, active segment `#26282c`.
- **Stat card**: `surface`, 14px radius, big number + muted label.
- **Distribution**: horizontal bars (mobile) / vertical bars (desktop); the most common bucket in accent.
- **Leaderboard**: mono rank, name, mono score; the current user's row is accent-tinted.

## Motion
Motion marks the moments that matter and stays short. All of it is off under `prefers-reduced-motion`.
- New history row: slides in (260ms); its badge pops (420ms overshoot).
- Pending answer: avatar ring pulses (1.4s loop).
- Reveal: the avatar photo goes from blurred and grey to sharp (1.1s) with an accent ring pulse; in the reveal modal, a one-shot confetti burst in accent / yes / no / text colors from behind the photo, then the name and stats rise in.
- Stats: distribution bars grow in on load (700ms).
- Phones vibrate briefly when an answer arrives, with a longer pattern for the correct guess.

## Behavior
- Answers are only Yes / No / Don't know; a wrong name guess returns No.
- A correct guess adds a "Correct" row, opens the reveal modal, and switches the game to the solved state.
- Everyone gets the same famous person each day; accounts unlock stats and comparison.
