/** The first thing the Tab key reaches. It goes past the map to the panel, which holds the same information. */
export function SkipLink() {
  return (
    <a
      className="skip-link"
      href="#panel"
      onClick={(event) => {
        event.preventDefault(); // In the build without a server, the part after # says which page is open.
        document.getElementById('panel')?.focus();
      }}
    >
      Skip the map
    </a>
  );
}
