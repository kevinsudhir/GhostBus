import { isRecorded } from './recorded';
import { recordedAddress } from './recordedAddress';

/** Asks the server, or reads the saved answer when there is no server. */
export function getData(address: string, options?: RequestInit): Promise<Response> {
  const place = isRecorded ? recordedAddress(address) : address;
  return options ? fetch(place, options) : fetch(place);
}
