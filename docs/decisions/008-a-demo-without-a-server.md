# 8. A public demo without a server

**Context.** People should be able to try GhostBus without installing anything, on a link that is always quick. Running the application and its database for that costs about $6 a month, whether or not anyone visits.

**Decision.** Build the user interface a second time, so that it plays the recording by itself in the browser. The application's answers are saved in `src/ghostbus-ui/recorded/results.json.gz`, and the build puts them beside the page as files.

**Why.** It is free to host, there is nothing to wake up, and no visitor can affect another. The results are still the application's own: a check in CI runs the application and fails if the saved answers differ from what it says now.

**Alternatives.** Hosting the application itself, which [works](../hosting.md) and shows everything. Letting it sleep between visits is cheap, but the first visitor would wait and might see an error.

**Drawbacks.** Searching for a bus stop and its next buses needs the application, so the public demo leaves it out. The saved answers must be made again whenever the rules change.
