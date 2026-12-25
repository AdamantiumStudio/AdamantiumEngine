### Changed

- Text is blended by the alpha of its color and the opacity it is drawn with as they are, where the glyph shader raised
  them by 1/2.2: text of an alpha of 50 % came out at 73 %. Shadows and glows of a translucent color are lighter too. How
  a reflection fades is as it was.
