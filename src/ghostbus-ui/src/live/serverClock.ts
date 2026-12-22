const JUMP_SECONDS = 5;
const CATCH_UP_RATE = 0.1;

/**
 * The city's time, estimated from what the server sends. Updates arrive slightly early or late, so small
 * differences are absorbed gradually: correcting them at once would make every bus twitch.
 * All times are in seconds, and `now` is this browser's clock.
 */
export class ServerClock {
  #time = 0;
  #setAt = 0;
  #difference = 0;

  sync(serverTime: number, now: number): void {
    const expected = this.time(now);
    const difference = serverTime - expected;
    const isJump = Math.abs(difference) > JUMP_SECONDS;
    this.#time = isJump ? serverTime : expected;
    this.#difference = isJump ? 0 : difference;
    this.#setAt = now;
  }

  time(now: number): number {
    const passed = now - this.#setAt;
    const limit = passed * CATCH_UP_RATE;
    return this.#time + passed + Math.min(limit, Math.max(-limit, this.#difference));
  }
}
