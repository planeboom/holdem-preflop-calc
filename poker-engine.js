(function (globalScope) {
  'use strict';

  const RANK_CHARS = ['2', '3', '4', '5', '6', '7', '8', '9', 'T', 'J', 'Q', 'K', 'A'];
  const RANK_LABELS = ['2', '3', '4', '5', '6', '7', '8', '9', '10', 'J', 'Q', 'K', 'A'];
  const SUIT_CHARS = ['s', 'h', 'd', 'c'];
  const SUIT_SYMBOLS = ['♠', '♥', '♦', '♣'];
  const CATEGORY_NAMES = ['高牌', '一对', '两对', '三条', '顺子', '同花', '葫芦', '四条', '同花顺'];

  // Lookup tables (fit comfortably in CPU L1/L2 cache)
  const FLUSH_TABLE = new Int32Array(8192);
  const STRAIGHT_TABLE = new Int32Array(8192);
  const TOP5_TABLE = new Int32Array(8192);
  const TOP3_TABLE = new Int32Array(8192);
  const TOP2_TABLE = new Int32Array(8192);
  const TOP_BIT_TABLE = new Int32Array(8192);

  const CARD_RANK_BIT = new Int32Array(52);
  const CARD_SUIT_LO = new Int32Array(52); // suits 0 (bits 0..12) and 1 (bits 16..28)
  const CARD_SUIT_HI = new Int32Array(52); // suits 2 (bits 0..12) and 3 (bits 16..28)
  const CARD_SUIT_INC = new Int32Array(52);

  (function initTables() {
    const straightMasks = [
      0x1F00, // A K Q J T
      0x0F80, // K Q J T 9
      0x07C0, // Q J T 9 8
      0x03E0, // J T 9 8 7
      0x01F0, // T 9 8 7 6
      0x00F8, // 9 8 7 6 5
      0x007C, // 8 7 6 5 4
      0x003E, // 7 6 5 4 3
      0x001F, // 6 5 4 3 2
      0x100F  // 5 4 3 2 A
    ];
    const straightHigh = [12, 11, 10, 9, 8, 7, 6, 5, 4, 3];

    for (let m = 0; m < 8192; m++) {
      let topBit = -1;
      let top2 = 0, top3 = 0, top5 = 0;
      let cnt = 0;
      for (let b = 12; b >= 0; b--) {
        if ((m & (1 << b)) !== 0) {
          if (topBit === -1) topBit = b;
          cnt++;
          if (cnt <= 2) top2 |= (1 << b);
          if (cnt <= 3) top3 |= (1 << b);
          if (cnt <= 5) top5 |= (1 << b);
        }
      }
      TOP_BIT_TABLE[m] = topBit;
      TOP2_TABLE[m] = top2;
      TOP3_TABLE[m] = top3;
      TOP5_TABLE[m] = top5;

      let stVal = 0;
      for (let s = 0; s < straightMasks.length; s++) {
        if ((m & straightMasks[s]) === straightMasks[s]) {
          stVal = (4 << 20) | straightHigh[s];
          break;
        }
      }
      STRAIGHT_TABLE[m] = stVal;

      if (cnt >= 5) {
        FLUSH_TABLE[m] = stVal !== 0
          ? ((8 << 20) | (stVal & 0xFFFFF))
          : ((5 << 20) | top5);
      }
    }

    for (let c = 0; c < 52; c++) {
      const r = c >> 2;
      const s = c & 3;
      const bit = 1 << r;
      CARD_RANK_BIT[c] = bit;
      CARD_SUIT_LO[c] = s < 2 ? (bit << (s << 4)) : 0;
      CARD_SUIT_HI[c] = s >= 2 ? (bit << ((s - 2) << 4)) : 0;
      CARD_SUIT_INC[c] = 1 << (s << 2);
    }
  })();

  function makeCard(rank, suit) {
    return (rank << 2) | suit;
  }

  function cardRank(card) {
    return card >> 2;
  }

  function cardSuit(card) {
    return card & 3;
  }

  function formatCard(card) {
    return RANK_CHARS[card >> 2] + SUIT_SYMBOLS[card & 3];
  }

  function formatCardAscii(card) {
    return RANK_CHARS[card >> 2] + SUIT_CHARS[card & 3];
  }

  function parseRankChar(ch) {
    const idx = RANK_CHARS.indexOf(ch.toUpperCase());
    return idx;
  }

  function parseSuitChar(ch) {
    const lower = ch.toLowerCase();
    if (lower === 's' || ch === '♠') return 0;
    if (lower === 'h' || ch === '♥') return 1;
    if (lower === 'd' || ch === '♦') return 2;
    if (lower === 'c' || ch === '♣') return 3;
    return -1;
  }

  function makeCombo(c1, c2) {
    return c1 > c2 ? [c1, c2] : [c2, c1];
  }

  function parseHand(rawInput) {
    if (!rawInput || !rawInput.trim()) {
      return { error: '请输入手牌，例如 AsKh、AKs、QQ 或点击下方牌面选牌' };
    }

    let s = rawInput.trim()
      .replace(/黑桃/g, 's')
      .replace(/红桃|红心/g, 'h')
      .replace(/方片|方块/g, 'd')
      .replace(/梅花|草花/g, 'c')
      .replace(/10/g, 'T')
      .replace(/[\s,\-\/]/g, '');

    if (!s.length) return { error: '手牌格式无效' };

    // Exact 2 cards: 4 chars
    if (s.length === 4) {
      let r1 = parseRankChar(s[0]), s1 = parseSuitChar(s[1]);
      let r2 = parseRankChar(s[2]), s2 = parseSuitChar(s[3]);
      if (r1 < 0 || s1 < 0 || r2 < 0 || s2 < 0) {
        const altS1 = parseSuitChar(s[0]), altR1 = parseRankChar(s[1]);
        const altS2 = parseSuitChar(s[2]), altR2 = parseRankChar(s[3]);
        if (altR1 >= 0 && altS1 >= 0 && altR2 >= 0 && altS2 >= 0) {
          r1 = altR1; s1 = altS1; r2 = altR2; s2 = altS2;
        }
      }
      if (r1 >= 0 && s1 >= 0 && r2 >= 0 && s2 >= 0) {
        const c1 = makeCard(r1, s1);
        const c2 = makeCard(r2, s2);
        if (c1 === c2) {
          return { error: `同一副手牌不能包含重复的牌 (${formatCard(c1)})` };
        }
        const combo = makeCombo(c1, c2);
        return {
          rawInput,
          displayName: `${formatCard(combo[0])} ${formatCard(combo[1])}`,
          description: '指定花色 (1种组合)',
          isExactCards: true,
          combos: [combo]
        };
      }
    }

    // 2 chars: Pair (AA) or all combos (AK)
    if (s.length === 2) {
      const r1 = parseRankChar(s[0]);
      const r2 = parseRankChar(s[1]);
      if (r1 >= 0 && r2 >= 0) {
        const hi = Math.max(r1, r2);
        const lo = Math.min(r1, r2);
        const combos = [];
        if (hi === lo) {
          for (let su1 = 0; su1 < 4; su1++) {
            for (let su2 = su1 + 1; su2 < 4; su2++) {
              combos.push(makeCombo(makeCard(hi, su1), makeCard(lo, su2)));
            }
          }
          const name = RANK_CHARS[hi] + RANK_CHARS[lo];
          return {
            rawInput,
            displayName: name,
            description: '口袋对子 (6种组合)',
            isExactCards: false,
            combos
          };
        } else {
          for (let su1 = 0; su1 < 4; su1++) {
            for (let su2 = 0; su2 < 4; su2++) {
              combos.push(makeCombo(makeCard(hi, su1), makeCard(lo, su2)));
            }
          }
          const name = RANK_CHARS[hi] + RANK_CHARS[lo];
          return {
            rawInput,
            displayName: name,
            description: '同花+杂色全部 (16种组合)',
            isExactCards: false,
            combos
          };
        }
      }
    }

    // 3 chars: AKs or AKo
    if (s.length === 3) {
      const r1 = parseRankChar(s[0]);
      const r2 = parseRankChar(s[1]);
      const suf = s[2].toLowerCase();
      if (r1 >= 0 && r2 >= 0 && (suf === 's' || suf === 'o')) {
        if (r1 === r2) {
          return { error: `对子 ${RANK_CHARS[r1]}${RANK_CHARS[r2]} 不分同花/非同花，直接输入 ${RANK_CHARS[r1]}${RANK_CHARS[r2]} 即可` };
        }
        const hi = Math.max(r1, r2);
        const lo = Math.min(r1, r2);
        const combos = [];
        if (suf === 's') {
          for (let su = 0; su < 4; su++) {
            combos.push(makeCombo(makeCard(hi, su), makeCard(lo, su)));
          }
          return {
            rawInput,
            displayName: RANK_CHARS[hi] + RANK_CHARS[lo] + 's',
            description: '同花 (4种组合)',
            isExactCards: false,
            combos
          };
        } else {
          for (let su1 = 0; su1 < 4; su1++) {
            for (let su2 = 0; su2 < 4; su2++) {
              if (su1 !== su2) combos.push(makeCombo(makeCard(hi, su1), makeCard(lo, su2)));
            }
          }
          return {
            rawInput,
            displayName: RANK_CHARS[hi] + RANK_CHARS[lo] + 'o',
            description: '杂色/非同花 (12种组合)',
            isExactCards: false,
            combos
          };
        }
      }
    }

    return { error: `无法识别手牌 "${rawInput}"。支持格式：AsKh、10s9s、A♠K♥、AA、AKs、AKo` };
  }

  function canonicalKey(a1, a2, b1, b2) {
    const map = [-1, -1, -1, -1];
    let nextSuit = 0;
    const cards = [a1, a2, b1, b2];
    const norm = [0, 0, 0, 0];
    for (let i = 0; i < 4; i++) {
      const r = cards[i] >> 2;
      const su = cards[i] & 3;
      if (map[su] === -1) map[su] = nextSuit++;
      norm[i] = (r << 2) | map[su];
    }
    if ((norm[0] >> 2) === (norm[1] >> 2) && norm[0] < norm[1]) {
      const t = norm[0]; norm[0] = norm[1]; norm[1] = t;
    }
    if ((norm[2] >> 2) === (norm[3] >> 2) && norm[2] < norm[3]) {
      const t = norm[2]; norm[2] = norm[3]; norm[3] = t;
    }
    return `${norm[0]}-${norm[1]}-${norm[2]}-${norm[3]}`;
  }

  function evaluate7(c0, c1, c2, c3, c4, c5, c6) {
    const cs = [c0, c1, c2, c3, c4, c5, c6];
    let slo = 0, shi = 0, sc = 0;
    let m1 = 0, m2 = 0, m3 = 0, m4 = 0;
    for (let i = 0; i < 7; i++) {
      const c = cs[i];
      slo |= CARD_SUIT_LO[c];
      shi |= CARD_SUIT_HI[c];
      sc += CARD_SUIT_INC[c];
      const bit = CARD_RANK_BIT[c];
      m4 |= m3 & bit;
      m3 |= m2 & bit;
      m2 |= m1 & bit;
      m1 |= bit;
    }

    const f = (sc + 0x3333) & 0x8888;
    if (f !== 0) {
      let sMask;
      if (f === 0x0008) sMask = slo & 0x1FFF;
      else if (f === 0x0080) sMask = (slo >>> 16) & 0x1FFF;
      else if (f === 0x0800) sMask = shi & 0x1FFF;
      else sMask = (shi >>> 16) & 0x1FFF;
      return FLUSH_TABLE[sMask];
    }

    if (m4 !== 0) {
      return (7 << 20) | (TOP_BIT_TABLE[m4] << 4) | TOP_BIT_TABLE[m1 ^ m4];
    }
    if (m3 !== 0) {
      const t = TOP_BIT_TABLE[m3];
      const pairMask = m2 ^ (1 << t);
      if (pairMask !== 0) return (6 << 20) | (t << 4) | TOP_BIT_TABLE[pairMask];
      const st = STRAIGHT_TABLE[m1];
      return st !== 0 ? st : ((3 << 20) | (t << 13) | TOP2_TABLE[m1 ^ m3]);
    }
    const st = STRAIGHT_TABLE[m1];
    if (st !== 0) return st;
    if (m2 !== 0) {
      if ((m2 & (m2 - 1)) !== 0) {
        const pairs = TOP2_TABLE[m2];
        return (2 << 20) | (pairs << 4) | TOP_BIT_TABLE[m1 ^ pairs];
      }
      const p = TOP_BIT_TABLE[m2];
      return (1 << 20) | (p << 13) | TOP3_TABLE[m1 ^ m2];
    }
    return TOP5_TABLE[m1];
  }

  function evaluateExact4CardMatchup(a1, a2, b1, b2) {
    const deckRank = new Int32Array(48);
    const deckLo = new Int32Array(48);
    const deckHi = new Int32Array(48);
    const deckInc = new Int32Array(48);

    let idx = 0;
    for (let c = 0; c < 52; c++) {
      if (c === a1 || c === a2 || c === b1 || c === b2) continue;
      deckRank[idx] = CARD_RANK_BIT[c];
      deckLo[idx] = CARD_SUIT_LO[c];
      deckHi[idx] = CARD_SUIT_HI[c];
      deckInc[idx] = CARD_SUIT_INC[c];
      idx++;
    }

    const aBit1 = CARD_RANK_BIT[a1], aBit2 = CARD_RANK_BIT[a2];
    const aLo = CARD_SUIT_LO[a1] | CARD_SUIT_LO[a2];
    const aHi = CARD_SUIT_HI[a1] | CARD_SUIT_HI[a2];
    const aInc = CARD_SUIT_INC[a1] + CARD_SUIT_INC[a2];

    const bBit1 = CARD_RANK_BIT[b1], bBit2 = CARD_RANK_BIT[b2];
    const bLo = CARD_SUIT_LO[b1] | CARD_SUIT_LO[b2];
    const bHi = CARD_SUIT_HI[b1] | CARD_SUIT_HI[b2];
    const bInc = CARD_SUIT_INC[b1] + CARD_SUIT_INC[b2];

    const flushTable = FLUSH_TABLE;
    const straightTable = STRAIGHT_TABLE;
    const top5Table = TOP5_TABLE;
    const top3Table = TOP3_TABLE;
    const top2Table = TOP2_TABLE;
    const topBitTable = TOP_BIT_TABLE;

    let win1 = 0, win2 = 0, ties = 0;
    const win1Cat = new Int32Array(9);
    const win2Cat = new Int32Array(9);
    const tieCat = new Int32Array(9);

    for (let i0 = 0; i0 < 44; i0++) {
      const r0 = deckRank[i0], lo0 = deckLo[i0], hi0 = deckHi[i0], sc0 = deckInc[i0];
      for (let i1 = i0 + 1; i1 < 45; i1++) {
        const r1 = deckRank[i1], lo1 = lo0 | deckLo[i1], hi1 = hi0 | deckHi[i1], sc1 = sc0 + deckInc[i1];
        const m2_1 = r0 & r1;
        const m1_1 = r0 | r1;
        for (let i2 = i1 + 1; i2 < 46; i2++) {
          const r2 = deckRank[i2], lo2 = lo1 | deckLo[i2], hi2 = hi1 | deckHi[i2], sc2 = sc1 + deckInc[i2];
          const m3_2 = m2_1 & r2;
          const m2_2 = m2_1 | (m1_1 & r2);
          const m1_2 = m1_1 | r2;
          for (let i3 = i2 + 1; i3 < 47; i3++) {
            const r3 = deckRank[i3], lo3 = lo2 | deckLo[i3], hi3 = hi2 | deckHi[i3], sc3 = sc2 + deckInc[i3];
            const m4_3 = m3_2 & r3;
            const m3_3 = m3_2 | (m2_2 & r3);
            const m2_3 = m2_2 | (m1_2 & r3);
            const m1_3 = m1_2 | r3;

            for (let i4 = i3 + 1; i4 < 48; i4++) {
              const r4 = deckRank[i4];
              const blo = lo3 | deckLo[i4];
              const bhi = hi3 | deckHi[i4];
              const bsc = sc3 + deckInc[i4];

              const bm4 = m4_3 | (m3_3 & r4);
              const bm3 = m3_3 | (m2_3 & r4);
              const bm2 = m2_3 | (m1_3 & r4);
              const bm1 = m1_3 | r4;

              // Player 1
              let score1;
              const f1 = (bsc + aInc + 0x3333) & 0x8888;
              if (f1 !== 0) {
                let sMask;
                if (f1 === 0x0008) sMask = (blo | aLo) & 0x1FFF;
                else if (f1 === 0x0080) sMask = ((blo | aLo) >>> 16) & 0x1FFF;
                else if (f1 === 0x0800) sMask = (bhi | aHi) & 0x1FFF;
                else sMask = ((bhi | aHi) >>> 16) & 0x1FFF;
                score1 = flushTable[sMask];
              } else {
                let pm4 = bm4 | (bm3 & aBit1);
                let pm3 = bm3 | (bm2 & aBit1);
                let pm2 = bm2 | (bm1 & aBit1);
                let pm1 = bm1 | aBit1;

                pm4 |= pm3 & aBit2;
                pm3 |= pm2 & aBit2;
                pm2 |= pm1 & aBit2;
                pm1 |= aBit2;

                if (pm4 !== 0) {
                  score1 = (7 << 20) | (topBitTable[pm4] << 4) | topBitTable[pm1 ^ pm4];
                } else if (pm3 !== 0) {
                  const t = topBitTable[pm3];
                  const pairMask = pm2 ^ (1 << t);
                  if (pairMask !== 0) {
                    score1 = (6 << 20) | (t << 4) | topBitTable[pairMask];
                  } else {
                    const st = straightTable[pm1];
                    score1 = st !== 0 ? st : ((3 << 20) | (t << 13) | top2Table[pm1 ^ pm3]);
                  }
                } else {
                  const st = straightTable[pm1];
                  if (st !== 0) {
                    score1 = st;
                  } else if (pm2 !== 0) {
                    if ((pm2 & (pm2 - 1)) !== 0) {
                      const pairs = top2Table[pm2];
                      score1 = (2 << 20) | (pairs << 4) | topBitTable[pm1 ^ pairs];
                    } else {
                      const p = topBitTable[pm2];
                      score1 = (1 << 20) | (p << 13) | top3Table[pm1 ^ pm2];
                    }
                  } else {
                    score1 = top5Table[pm1];
                  }
                }
              }

              // Player 2
              let score2;
              const f2 = (bsc + bInc + 0x3333) & 0x8888;
              if (f2 !== 0) {
                let sMask;
                if (f2 === 0x0008) sMask = (blo | bLo) & 0x1FFF;
                else if (f2 === 0x0080) sMask = ((blo | bLo) >>> 16) & 0x1FFF;
                else if (f2 === 0x0800) sMask = (bhi | bHi) & 0x1FFF;
                else sMask = ((bhi | bHi) >>> 16) & 0x1FFF;
                score2 = flushTable[sMask];
              } else {
                let pm4 = bm4 | (bm3 & bBit1);
                let pm3 = bm3 | (bm2 & bBit1);
                let pm2 = bm2 | (bm1 & bBit1);
                let pm1 = bm1 | bBit1;

                pm4 |= pm3 & bBit2;
                pm3 |= pm2 & bBit2;
                pm2 |= pm1 & bBit2;
                pm1 |= bBit2;

                if (pm4 !== 0) {
                  score2 = (7 << 20) | (topBitTable[pm4] << 4) | topBitTable[pm1 ^ pm4];
                } else if (pm3 !== 0) {
                  const t = topBitTable[pm3];
                  const pairMask = pm2 ^ (1 << t);
                  if (pairMask !== 0) {
                    score2 = (6 << 20) | (t << 4) | topBitTable[pairMask];
                  } else {
                    const st = straightTable[pm1];
                    score2 = st !== 0 ? st : ((3 << 20) | (t << 13) | top2Table[pm1 ^ pm3]);
                  }
                } else {
                  const st = straightTable[pm1];
                  if (st !== 0) {
                    score2 = st;
                  } else if (pm2 !== 0) {
                    if ((pm2 & (pm2 - 1)) !== 0) {
                      const pairs = top2Table[pm2];
                      score2 = (2 << 20) | (pairs << 4) | topBitTable[pm1 ^ pairs];
                    } else {
                      const p = topBitTable[pm2];
                      score2 = (1 << 20) | (p << 13) | top3Table[pm1 ^ pm2];
                    }
                  } else {
                    score2 = top5Table[pm1];
                  }
                }
              }

              if (score1 > score2) {
                win1++;
                win1Cat[score1 >> 20]++;
              } else if (score2 > score1) {
                win2++;
                win2Cat[score2 >> 20]++;
              } else {
                ties++;
                tieCat[score1 >> 20]++;
              }
            }
          }
        }
      }
    }

    return { win1, win2, ties, win1Cat, win2Cat, tieCat };
  }

  function calculatePreflopExact(rawHand1, rawHand2) {
    const t0 = typeof performance !== 'undefined' ? performance.now() : Date.now();
    const hand1 = typeof rawHand1 === 'string' ? parseHand(rawHand1) : rawHand1;
    if (!hand1 || hand1.error) return { error: '手牌 1 错误：' + (hand1 ? hand1.error : '无效') };

    const hand2 = typeof rawHand2 === 'string' ? parseHand(rawHand2) : rawHand2;
    if (!hand2 || hand2.error) return { error: '手牌 2 错误：' + (hand2 ? hand2.error : '无效') };

    const groups = new Map();
    let validPairs = 0;

    for (let i = 0; i < hand1.combos.length; i++) {
      const [a1, a2] = hand1.combos[i];
      for (let j = 0; j < hand2.combos.length; j++) {
        const [b1, b2] = hand2.combos[j];
        if (a1 === b1 || a1 === b2 || a2 === b1 || a2 === b2) continue;
        validPairs++;
        const key = canonicalKey(a1, a2, b1, b2);
        const existing = groups.get(key);
        if (existing) {
          existing.weight++;
        } else {
          groups.set(key, { a1, a2, b1, b2, weight: 1 });
        }
      }
    }

    if (validPairs === 0) {
      return { error: '手牌冲突：两副手牌包含相同的牌，无法组成有效对局' };
    }

    let totalWin1 = 0, totalWin2 = 0, totalTies = 0;
    const totalWin1Cat = new Array(9).fill(0);
    const totalWin2Cat = new Array(9).fill(0);
    const totalTieCat = new Array(9).fill(0);

    for (const grp of groups.values()) {
      const r = evaluateExact4CardMatchup(grp.a1, grp.a2, grp.b1, grp.b2);
      const wt = grp.weight;
      totalWin1 += r.win1 * wt;
      totalWin2 += r.win2 * wt;
      totalTies += r.ties * wt;
      for (let k = 0; k < 9; k++) {
        totalWin1Cat[k] += r.win1Cat[k] * wt;
        totalWin2Cat[k] += r.win2Cat[k] * wt;
        totalTieCat[k] += r.tieCat[k] * wt;
      }
    }

    const totalBoards = totalWin1 + totalWin2 + totalTies;
    const win1Pct = (totalWin1 * 100) / totalBoards;
    const win2Pct = (totalWin2 * 100) / totalBoards;
    const tiePct = (totalTies * 100) / totalBoards;
    const equity1Pct = ((totalWin1 + totalTies * 0.5) * 100) / totalBoards;
    const equity2Pct = ((totalWin2 + totalTies * 0.5) * 100) / totalBoards;
    const elapsedMs = Math.round((typeof performance !== 'undefined' ? performance.now() : Date.now()) - t0);

    return {
      hand1,
      hand2,
      totalBoards,
      win1: totalWin1,
      win2: totalWin2,
      ties: totalTies,
      win1Pct,
      win2Pct,
      tiePct,
      equity1Pct,
      equity2Pct,
      ratioText: formatJiJiKaiRatio(equity1Pct),
      colloquialText: formatJiJiKaiColloquial(equity1Pct),
      validComboPairs: validPairs,
      canonicalGroups: groups.size,
      elapsedMs,
      win1ByCategory: totalWin1Cat,
      win2ByCategory: totalWin2Cat,
      tieByCategory: totalTieCat
    };
  }

  function formatJiJiKaiRatio(eq1Pct) {
    const a = Math.round(eq1Pct) / 10;
    const b = Math.round((10 - a) * 10) / 10;
    return `${a.toFixed(1)} : ${b.toFixed(1)} 开`;
  }

  function formatJiJiKaiColloquial(eq1Pct) {
    const diff = Math.abs(eq1Pct - 50.0);
    if (diff < 0.05) return '纯五五开（完全均势）';
    if (diff <= 3.0) return '五五开（经典跑马 / 抛硬币）';
    if (eq1Pct > 53.0 && eq1Pct < 56.5) return '接近五五开（手牌1微优 / 跑马）';
    if (eq1Pct < 47.0 && eq1Pct > 43.5) return '接近五五开（手牌2微优 / 跑马）';
    if (eq1Pct >= 93.0) return '九五开以上（绝对压制）';
    if (eq1Pct <= 7.0) return '零五开以下（极端劣势）';
    if (eq1Pct >= 63.0 && eq1Pct <= 67.0) return '六五 / 三五开（手牌1占优）';
    if (eq1Pct >= 33.0 && eq1Pct <= 37.0) return '三五 / 六五开（手牌2占优）';

    const cn = ['零', '一', '二', '三', '四', '五', '六', '七', '八', '九', '十'];
    let r1 = Math.round(eq1Pct / 10.0);
    if (r1 < 1) r1 = 1;
    if (r1 > 9) r1 = 9;
    const r2 = 10 - r1;
    let tag = cn[r1] + cn[r2] + '开';
    if (eq1Pct >= 78.0) tag += '（大幅领先）';
    else if (eq1Pct <= 22.0) tag += '（大幅落后）';
    else if (eq1Pct >= 56.5) tag += '（手牌1占优）';
    else if (eq1Pct <= 43.5) tag += '（手牌2占优）';
    return tag;
  }

  const PokerEngine = {
    RANK_CHARS,
    RANK_LABELS,
    SUIT_CHARS,
    SUIT_SYMBOLS,
    CATEGORY_NAMES,
    makeCard,
    cardRank,
    cardSuit,
    formatCard,
    formatCardAscii,
    parseHand,
    evaluate7,
    calculatePreflopExact,
    formatJiJiKaiRatio,
    formatJiJiKaiColloquial
  };

  // Export for Node.js, Web Worker, or Browser Window
  if (typeof module !== 'undefined' && module.exports) {
    module.exports = PokerEngine;
  } else if (typeof importScripts === 'function') {
    globalScope.PokerEngine = PokerEngine;
    globalScope.onmessage = function (e) {
      const { id, hand1, hand2 } = e.data;
      const result = calculatePreflopExact(hand1, hand2);
      globalScope.postMessage({ id, result });
    };
  } else {
    globalScope.PokerEngine = PokerEngine;
  }
})(typeof self !== 'undefined' ? self : this);
