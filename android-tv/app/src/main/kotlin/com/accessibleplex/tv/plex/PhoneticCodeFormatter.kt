package com.accessibleplex.tv.plex

object PhoneticCodeFormatter {
    private val natoMap: Map<Char, String> = mapOf(
        'A' to "Alpha",
        'B' to "Bravo",
        'C' to "Charlie",
        'D' to "Delta",
        'E' to "Echo",
        'F' to "Foxtrot",
        'G' to "Golf",
        'H' to "Hotel",
        'I' to "India",
        'J' to "Juliett",
        'K' to "Kilo",
        'L' to "Lima",
        'M' to "Mike",
        'N' to "November",
        'O' to "Oscar",
        'P' to "Papa",
        'Q' to "Quebec",
        'R' to "Romeo",
        'S' to "Sierra",
        'T' to "Tango",
        'U' to "Uniform",
        'V' to "Victor",
        'W' to "Whiskey",
        'X' to "X-ray",
        'Y' to "Yankee",
        'Z' to "Zulu",
        '0' to "Zero",
        '1' to "One",
        '2' to "Two",
        '3' to "Three",
        '4' to "Four",
        '5' to "Five",
        '6' to "Six",
        '7' to "Seven",
        '8' to "Eight",
        '9' to "Nine"
    )

    fun phoneticWord(c: Char): String {
        val upper = c.uppercaseChar()
        return natoMap[upper] ?: upper.toString()
    }

    fun formatCharacterSpoken(index: Int, total: Int, c: Char): String {
        val upper = c.uppercaseChar()
        val word = phoneticWord(upper)
        return if (upper.isDigit()) {
            "Character ${index + 1} of $total: digit $word"
        } else {
            "Character ${index + 1} of $total: $upper, as in $word"
        }
    }

    fun formatFullPhoneticSpoken(code: String): String {
        val clean = code.trim().uppercase()
        if (clean.isEmpty()) return ""
        val spelled = clean.map { ch ->
            val word = phoneticWord(ch)
            if (ch.isDigit()) "digit $word" else "$ch, $word"
        }.joinToString(". ")
        return "Your ${clean.length}-character Plex code is: $spelled."
    }

    fun formatInlinePhoneticLabel(code: String): String {
        val clean = code.trim().uppercase()
        if (clean.isEmpty()) return ""
        return clean.map { phoneticWord(it) }.joinToString(" · ")
    }
}
