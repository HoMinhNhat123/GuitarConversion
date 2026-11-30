\version "2.24.0"
\header { title = "Ode to Joy" composer = "L. van Beethoven" tagline = ##f }
\paper { #(set-paper-size "a4") }
upper = \relative c' { \clef treble \key c \major \time 4/4 \tempo 4 = 96
  e4 e f g | g f e d | c c d e | e4. d8 d2 |
  e4 e f g | g f e d | c c d e | d4. c8 c2 \bar "|." }
lower = \relative c { \clef bass \key c \major \time 4/4
  <c e g>2 <c e g> | <b d g> <c e g> | <c e g> <b d g> | <c e g> <b d g> |
  <c e g>2 <c e g> | <b d g> <c e g> | <c e g> <b d g> | <g d' f> <c e g> }
\score { \new PianoStaff << \new Staff \upper \new Staff \lower >> \layout { } }
