/** The file that holds the answer to a request, in the build without a server. */
export function recordedAddress(address: string): string {
  return `data/${address.replace('/api/', '').replace(/[^\w/-]+/g, '-')}.json`;
}
