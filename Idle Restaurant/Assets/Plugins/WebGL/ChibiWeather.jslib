// The player's clock and time zone, for the cafe's day and night and its weather (CafeWeather). Only the zone's name
// is used ("Europe/Istanbul"): it picks a big city in that zone, never the player's own position.
mergeInto(LibraryManager.library, {
  ChibiTimeZone: function () {
    var zone = "";
    try { zone = Intl.DateTimeFormat().resolvedOptions().timeZone || ""; } catch (e) {}
    var size = lengthBytesUTF8(zone) + 1;
    var buffer = _malloc(size);
    stringToUTF8(zone, buffer, size);
    return buffer;
  },
  // Minutes since local midnight (Unity's DateTime.Now on the web is not reliably local).
  ChibiLocalMinutes: function () {
    var d = new Date();
    return d.getHours() * 60 + d.getMinutes();
  },
});
