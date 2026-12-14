/**
 * Text diffing engine for SafeTyper
 * Uses a word-level diff algorithm for better performance
 */

import type { DiffOperation } from './types';

/**
 * Tokenize text into words and whitespace
 */
function tokenize(text: string): string[] {
  return text.split(/(\s+)/).filter((token) => token.length > 0);
}

/**
 * Generate word-level diff operations between two texts
 * Uses dynamic programming for efficient computation
 */
export function diffTexts(oldText: string, newText: string): DiffOperation[] {
  const oldWords = tokenize(oldText);
  const newWords = tokenize(newText);

  // Create DP table for edit distance
  const dp: number[][] = Array(oldWords.length + 1)
    .fill(null)
    .map(() => Array(newWords.length + 1).fill(0));

  // Initialize base cases
  for (let i = 0; i <= oldWords.length; i++) {
    dp[i][0] = i;
  }
  for (let j = 0; j <= newWords.length; j++) {
    dp[0][j] = j;
  }

  // Fill DP table
  for (let i = 1; i <= oldWords.length; i++) {
    for (let j = 1; j <= newWords.length; j++) {
      if (oldWords[i - 1] === newWords[j - 1]) {
        dp[i][j] = dp[i - 1][j - 1];
      } else {
        dp[i][j] = Math.min(
          dp[i - 1][j] + 1, // deletion
          dp[i][j - 1] + 1, // insertion
          dp[i - 1][j - 1] + 1 // substitution
        );
      }
    }
  }

  // Backtrack to generate operations
  const operations: DiffOperation[] = [];
  let i = oldWords.length;
  let j = newWords.length;

  while (i > 0 || j > 0) {
    if (i > 0 && j > 0 && oldWords[i - 1] === newWords[j - 1]) {
      operations.unshift({ type: 'equal', text: oldWords[i - 1] });
      i--;
      j--;
    } else if (i > 0 && j > 0 && dp[i][j] === dp[i - 1][j - 1] + 1) {
      // Substitution - treat as delete + insert
      operations.unshift({ type: 'delete', text: oldWords[i - 1] });
      operations.unshift({ type: 'insert', text: newWords[j - 1] });
      i--;
      j--;
    } else if (i > 0 && dp[i][j] === dp[i - 1][j] + 1) {
      operations.unshift({ type: 'delete', text: oldWords[i - 1] });
      i--;
    } else if (j > 0 && dp[i][j] === dp[i][j - 1] + 1) {
      operations.unshift({ type: 'insert', text: newWords[j - 1] });
      j--;
    }
  }

  return operations;
}
