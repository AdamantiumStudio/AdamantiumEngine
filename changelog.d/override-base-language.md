### Added

- A language file changes the phrases of a library's table in the project's base language too:
  `<Language Overrides="TextBoxStrings">` in `TextBoxStrings.en.alang` makes no table of its own. Until now such a file
  could change every language but the base one, and in that one it did nothing, without a word.
- `AUL011`: the build warns of a file in the base language that is named as a library's table and has only its phrases,
  and says what to write.

### Fixed

- A phrase an application gives a library's table is shown when the application has set no language, and in a language
  the table lacks, where the table answers in its base language.
