/** The time shown in a replay. All times are in seconds, and `now` is this browser's clock. */
export class ReplayClock {
  readonly from: number;
  readonly to: number;
  readonly loops: boolean;
  speed: number;
  #time: number;
  #setAt = 0;
  #isPlaying = false;
  #isWaiting = false;

  /** @param loops Starts again at the end instead of stopping. */
  constructor(from: number, to: number, speed: number, loops = false) {
    this.from = from;
    this.to = to;
    this.loops = loops;
    this.speed = speed;
    this.#time = from;
  }

  get isPlaying() {
    return this.#isPlaying;
  }

  time(now: number): number {
    if (this.#isPlaying && !this.#isWaiting) {
      const next = this.#time + (now - this.#setAt) * this.speed;
      const isOver = next >= this.to;
      this.#time = !isOver ? next : this.loops ? this.from : this.to;
      this.#isPlaying = !isOver || this.loops;
    }
    this.#setAt = now;
    return this.#time;
  }

  play(now: number) {
    if (this.time(now) >= this.to) {
      this.#time = this.from;
    }
    this.#isPlaying = true;
  }

  pause(now: number) {
    this.time(now);
    this.#isPlaying = false;
  }

  /** Holds the time until the data for it has arrived. */
  setWaiting(isWaiting: boolean, now: number) {
    this.time(now);
    this.#isWaiting = isWaiting;
  }

  setSpeed(speed: number, now: number) {
    this.time(now);
    this.speed = speed;
  }

  seek(time: number, now: number) {
    this.time(now);
    this.#time = Math.min(this.to, Math.max(this.from, time));
  }
}
