/// Tier-1 deterministic Rust pre-cleaner (~0ms).
/// Strips vocal filler disfluencies (um, uh, erm, hmm), collapses immediate word stutters
/// ("I I think" -> "I think"), and normalizes whitespace & punctuation spacing.
pub fn preclean_transcript(input: &str) -> String {
    let trimmed = input.trim();
    if trimmed.is_empty() {
        return String::new();
    }

    let raw_tokens: Vec<&str> = trimmed.split_whitespace().collect();
    let mut kept: Vec<String> = Vec::with_capacity(raw_tokens.len());

    for token in raw_tokens {
        let clean_word = token
            .trim_matches(|c: char| !c.is_alphanumeric() && c != '\'')
            .to_ascii_lowercase();

        // Remove pure vocal hesitation fillers
        if matches!(
            clean_word.as_str(),
            "um" | "uh" | "uhh" | "umm" | "erm" | "hmm" | "hm" | "ah" | "ahh"
        ) {
            continue;
        }

        // Collapse immediate stuttered duplicate words ("the the", "I I")
        if let Some(prev) = kept.last() {
            let prev_clean = prev
                .trim_matches(|c: char| !c.is_alphanumeric() && c != '\'')
                .to_ascii_lowercase();
            if !clean_word.is_empty() && clean_word == prev_clean && !prev.ends_with(['.', '?', '!']) {
                continue;
            }
        }

        kept.push(token.to_string());
    }

    let mut joined = kept.join(" ");
    // Fix stray spaces before punctuation
    for punct in [",", ".", "?", "!", ";", ":"] {
        let bad = format!(" {punct}");
        while joined.contains(&bad) {
            joined = joined.replace(&bad, punct);
        }
    }

    // Capitalize first letter if lowercase
    let mut chars = joined.chars();
    match chars.next() {
        Some(first) if first.is_ascii_lowercase() => {
            format!("{}{}", first.to_ascii_uppercase(), chars.as_str())
        }
        _ => joined,
    }
}

#[cfg(test)]
mod tests {
    use super::preclean_transcript;

    #[test]
    fn strips_fillers_and_stutters() {
        assert_eq!(
            preclean_transcript("um I I think uh we should ship tomorrow"),
            "I think we should ship tomorrow"
        );
    }

    #[test]
    fn normalizes_punctuation_spacing() {
        assert_eq!(
            preclean_transcript("hello , world !"),
            "Hello, world!"
        );
    }
}
