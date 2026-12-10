### Fixed

- A trimmed line that does not wrap ends in an ellipsis when only its last letter is past the edge, as when its last word
  does not fit after a blank ("Smooth · 60 m"). Before, it was drawn whole, past its room. The last letter is cut only
  when its ink is past the edge; past it by its side bearing alone, the line is left whole.
