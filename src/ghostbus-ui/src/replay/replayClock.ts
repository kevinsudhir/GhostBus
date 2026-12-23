/** The time shown in a replay. All times are in seconds, and `now` is this browser's clock. */
export class ReplayClock {
  readonly from: number;
  readonly to: number;
  speed: number;
  #time: number;
  #setAt = 0;
  #isPlaying = false;
  #isWaiting = false;

  constructor(from: number, to: number, speed: number) {
    this.from = from;
    this.to = to;
    this.speed = speed;
    this.#time = from;
  }

  get isPlaying() {
    return this.#isPlaying;
  }

  time(now: number): number {
    if (this.#isPlaying && !this.#isWaiting) {
      this.#time = Math.min(this.to, this.#time + (now - this.#setAt) * this.speed);
      this.#isPlaying = this.#time < this.to;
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
