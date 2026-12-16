var UnoAppManifest = {
    displayName: "Puddle"
}

// Open the connections to the weather service while the application is still downloading.
for (const host of ["https://geocoding-api.open-meteo.com", "https://api.open-meteo.com"]) {
    const link = document.createElement("link");
    link.rel = "preconnect";
    link.href = host;
    link.crossOrigin = "anonymous";
    document.head.appendChild(link);
}
