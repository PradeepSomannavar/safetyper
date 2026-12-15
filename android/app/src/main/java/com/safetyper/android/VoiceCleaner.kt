package com.safetyper.android

object VoiceCleaner {
    private val fillers = setOf("um", "uh", "uhh", "umm", "erm", "hmm", "hm", "ah", "ahh")

    fun preclean(input: String): String {
        val trimmed = input.trim()
        if (trimmed.isEmpty()) return ""

        val tokens = trimmed.split(Regex("\\s+"))
        val kept = ArrayList<String>(tokens.size)
        for (token in tokens) {
            val clean = token.trim { !it.isLetterOrDigit() && it != '\'' }.lowercase()
            if (clean in fillers) continue
            val prev = kept.lastOrNull()
            if (prev != null) {
                val prevClean = prev.trim { !it.isLetterOrDigit() && it != '\'' }.lowercase()
                if (clean.isNotEmpty() && clean == prevClean && !prev.endsWith('.') && !prev.endsWith('?') && !prev.endsWith('!')) {
                    continue
                }
            }
            kept.add(token)
        }

        var joined = kept.joinToString(" ")
        for (p in listOf(",", ".", "?", "!", ";", ":")) {
            while (joined.contains(" $p")) joined = joined.replace(" $p", p)
        }
        return if (joined.isNotEmpty() && joined[0].isLowerCase()) {
            joined[0].uppercaseChar() + joined.substring(1)
        } else {
            joined
        }
    }
}
