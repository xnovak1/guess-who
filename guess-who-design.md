# Guess Who — UI Design Spec ("The interrogation")

The game is a conversation with today's mystery person. You ask in chat bubbles, they answer Yes / No / I don't know, and a case file next to the chat collects what you have learned. Warm, playful and colorful, in a light and a dark theme. Mobile-first; on desktop the case file moves into a sticky left column.

## Screens
| Screen | Notes |
|---|---|
| Game (phone) | Compact case file on top (small portrait, date, "Today's mystery person", How to play, progress meter, collapsible "What you know"). Below: the conversation, oldest first. The question input is docked at the bottom of the screen. |
| Game (desktop, ≥ 960px) | Two columns: a 360px sticky case file (large 5:4 portrait, clue board open) and the conversation with the docked input. Max width 1080px. |
| First visit | The mystery person's greeting bubble explains the rules; "Try one of these" quick-reply chips ask a starter question in one tap. |
| Waiting | Your bubble plus a typing bubble (three bouncing dots); the portrait pulses. |
| Solved | Portrait shows the photo with a gold ring and the name. The last answer is a gold-bordered "Correct! It's …" bubble with the photo. The dock becomes a card with the countdown to the next person, "See today's result" and "See your stats" / "Sign up to track stats". |
| Out of questions | The dock becomes an "Out of questions" card with the countdown. |
| Reveal | Modal: tilted gold-framed photo, gold "CORRECT" pill, name in the display face, stats, Share / See stats. |
| Account, admin | Same layouts as before; they pick up the new tokens, type and both themes. |

## Themes
Colors are defined once with `light-dark()` in `src/styles/tokens.css`. `color-scheme` on `<html>` picks the side: the system setting by default, or the player's choice from the header toggle (`data-theme="light" | "dark"`, remembered in `localStorage`).

| Token | Light | Dark | Use |
|---|---|---|---|
| `bg-canvas` / `bg-app` | `#efe8dc` / `#f6f1e8` | `#110f16` / `#15131b` | Page |
| `surface` / `surface-raised` | `#fffdf8` / `#ffffff` | `#1f1c27` / `#1b1922` | Cards, bubbles, inputs / modals |
| `surface-active(-strong)` | `#efe7d9` / `#e5dac7` | `#2a2634` / `#343041` | Tracks, selected segments |
| `border` / `border-subtle` | `#e1d6c3` / `#ebe3d5` | `#34303f` / `#25222e` | 1px borders |
| `border-focus` | `#5b4fd6` | `#9d93ff` | Focus |
| `text` / `muted` / `faint` | `#1f1a14` / `#6a6054` / `#857a6c` | `#f4f1f8` / `#aaa3b8` / `#8c859b` | Text |
| `accent` | `oklch(0.52 0.21 280)` | `oklch(0.74 0.16 282)` | Violet: your bubbles, Ask, primary buttons, meter, links |
| `gold` | `oklch(0.8 0.16 80)` | `oklch(0.85 0.15 88)` | The "?" mark, Correct, the win |
| `yes` / `no` (+ `-tint`) | green / red, darker in light | green / red | Answer bubbles, clue board |

The mystery person's mark: a violet gradient tile (`accent` → `oklch(0.4 0.18 300)`), rotated −6°, with a gold "?" in the display face. It is the logo, the chat avatar, and the hidden portrait.

## Typography
- **Bricolage Grotesque** (500–800) for display: wordmark, headings, names, answers, buttons.
- **DM Sans** (400–700) for UI and body text. **DM Mono** (400/500) for eyebrows, counts, question numbers and the countdown.
- Scale: wordmark 22/800 · case-file title 22 (phone) / 30 (desktop) /800 · answers 17/700 · reveal name 32 / 42 /800 · body 15 · meta 11–13.

## Spacing, radius, elevation
- Page padding 16px (phone) / 32px (≥ 768px); header 60 / 68px.
- Radius: controls 14 · cards 18 · large cards 24 · bubbles 20 (6 on the tail corner) · modals 28 · pills 999.
- Cards and bubbles carry a soft warm shadow (`--shadow-card`); the input is a pill with a 1.5px border that turns `border-focus` on focus.

## Components
- **Bubbles**: yours right-aligned on `accent` with the mono question number beside it; theirs left-aligned with the mark avatar. Yes / No replies use the answer tint and color; "I don't know." stays neutral.
- **Clue board ("What you know")**: count badge; "Confirmed" lists Yes questions (✓ on green tint); "Ruled out" lists No questions (✕, struck through on red tint). Open on desktop, collapsed on phones.
- **Progress meter**: mono "N / M asked" and "K left" over a 6px track; turns `no` red at 5 or fewer left.
- **Countdown**: mono eyebrow "NEXT PERSON IN" + mono 28/500 `hh:mm:ss` to the next UTC midnight.
- **Theme toggle**: round 40px button in the header with a moon or sun icon.

## Motion
Off under `prefers-reduced-motion`.
- New exchange rises in (280ms); the reply pops (420ms overshoot).
- Typing dots bounce while waiting; the portrait ring pulses.
- Solved: the portrait photo goes from blurred and grey to sharp.
- The conversation scrolls the newest message into view.

## Behavior
- Answers are only Yes / No / Don't know; a wrong name guess returns No.
- A correct guess adds the "Correct!" bubble, opens the reveal modal and switches the game to the solved state.
- Everyone gets the same famous person each day; accounts unlock stats and comparison.
