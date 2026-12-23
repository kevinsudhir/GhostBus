# 6. Buses are drawn a minute behind

**Context.** Buses report every 20 to 30 seconds, and their positions arrive about 13 seconds later. Moving a marker as each one arrives makes it jump.

**Decision.** Draw the map 60 seconds behind, and move each bus steadily along its route between two positions that are already known. A bus is never moved on a guess.

**Why 60.** The first plan was 30. Measured on a real recording of Leeds:

| Delay | Movement that had not arrived when it was needed |
|---|---|
| 30 seconds | 35% |
| 45 seconds | 6% |
| **60 seconds** | **0.4%** |

**Alternatives.** Predicting where each bus will be keeps the map up to date, but buses then slide backwards whenever the guess was wrong.

**Drawbacks.** The map is a minute old. A person at a bus stop would want to know that, so this is a map for understanding a city, not for catching a bus.
