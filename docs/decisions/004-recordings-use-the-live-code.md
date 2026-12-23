# 4. Recordings go through the live code

**Context.** The demo must work without a key, an account or a rush hour. The easy way is a file of ready-made results.

**Decision.** Record the raw data and process it exactly like live data. The only difference is the class that supplies it: `BodsPositionSource` or `RecordingPositionSource`, both behind `IPositionSource`.

**Why.** What a visitor sees is what the code does today, not what it did when the file was made. A recording is also a large, realistic test: `DemoRecordingTests` fails if a rule change alters any alert.

**Alternatives.** Generated data is smaller and easy to control, but it is never as strange as the real thing. Real recordings showed buses jumping to the far side of a circular route, trackers set to the wrong trip, and trams that would all have been "ghosts".

**Drawbacks.** The first start takes under a minute while the recording is processed, and the files add several megabytes to the repository.
