function icon(name) {
  const paths = {
    pet:'<path d="M7 7C6 5 4 4 3 4c0 3 0 5 1 6a8 8 0 0 0-1 4c0 4 4 6 9 6s9-2 9-6c0-1.6-.4-2.8-1-4 1-1 1-3 1-6-1 0-3 1-4 3a17 17 0 0 0-10 0Z"/><path d="M8 12v1m8-1v1m-5 2q1 1.2 2 0"/>',
    popout:'<rect x="2" y="4" width="20" height="16" rx="2.5"/><rect x="11" y="11" width="8" height="6" rx="1.2" fill="currentColor" stroke="none"/><path d="M6 11.5V8h3.5"/>',
    agenda:'<rect x="3" y="5" width="18" height="16" rx="3"/><path d="M7.5 3v4m9-4v4M3 10h18m-14 4h.1m3.4 0H17M7 17.5h.1m3.4 0H15"/>',
    close:'<path d="m6 6 12 12M6 18 18 6"/>',
    flag: '<path d="M5 21V4m0 1c5-5 9 3 15-1v10c-6 4-10-4-15 1"/>',
    window: '<rect x="2" y="4" width="20" height="16" rx="3"/><path d="M2 9h20M6 6.5h.1m2.9 0h.1M9 14.5l2 2 4-4"/>',
    desktop: '<rect x="2" y="3.5" width="20" height="14" rx="2.5"/><path d="M12 18v3m-4 0h8"/><path d="M7.5 9.1 10.8 12l5.4-5"/>',
    calendar: '<rect x="3.5" y="5" width="17" height="16" rx="3"/><path d="M7.5 3v4M16.5 3v4M4 10h16M8 14h1m3 0h1m3 0h.1M8 17h1m3 0h1"/>',
    volume: '<path d="M11 4 6 8H3v8h3l5 4ZM15 8q4 4 0 8m3-11q7 7 0 14"/>',
    mute: '<path d="M11 4 6 8H3v8h3l5 4ZM16 9l6 6m0-6-6 6"/>',
    timer: '<circle cx="12" cy="14" r="8"/><path d="M9.5 2h5M12 2v3m6.1 3 1.7-1.9M12 14l3-3.8"/>',
    play: '<path fill="currentColor" d="M6.5 4.8a.8.8 0 0 1 1.2-.7l11.4 7.2a.82.82 0 0 1 0 1.4L7.7 19.9a.8.8 0 0 1-1.2-.7Z"/>',
    pause: '<path stroke-width="3.7" d="M8 5v14M16 5v14"/>',
    sliders: '<circle cx="8" cy="7" r="2.5"/><circle cx="16" cy="17" r="2.5"/><path d="M3 7h2.5m5 0H21M3 17h10.5m5 0H21"/>',
    plus: '<path d="M12 4v16M4 12h16" stroke-width="2.1"/>',
    check: '<path d="m4.5 12.5 5 5 10-11" stroke-width="2.1"/>',
    checked: '<circle cx="12" cy="12" r="9"/><path d="m8 12 2.7 2.7 5.3-5.6"/>',
    alarm: '<circle cx="12" cy="13.5" r="8"/><path d="M12 9v4.5l3 1.7M6.5 3 3 6.5M17.5 3 21 6.5M6 19l-1 2m13-2 1 2"/>',
    sparkles: '<path d="M10.1 4.4c.9 5.1 2.4 6.8 7.6 7.8-5.2 1-6.7 2.5-7.6 7.8-1-5.3-2.5-6.8-7.6-7.8 5.1-1 6.6-2.7 7.6-7.8ZM18.5 2v5M16 4.5h5M19 17v4m-2-2h4"/>',
    history: '<path d="M3.5 11a8.5 8.5 0 1 1 2.2 7M3.5 5.5V11H9m3-3v5l3 1.8"/>',
    back: '<path d="m10 5-7 7 7 7M3 12h17"/>',
    ring: '<path d="M5 10a7 7 0 0 1 14 0c0 5 2.1 5 2.1 7 0 .6-.6 1-1.2 1H4.1c-.6 0-1.2-.4-1.2-1 0-2 2.1-2 2.1-7ZM10 21q2 1.4 4 0M2 7q.4-2.3 2.5-4M22 7q-.4-2.3-2.5-4"/>',
    info: '<circle cx="12" cy="12" r="9"/><path d="M12 11v5m0-9v.3"/>',
    trash: '<path d="M3.5 6h17M9 6V3h6v3M6 6l.8 13a2 2 0 0 0 2 2h6.4a2 2 0 0 0 2-2l.8-13M10 10v7m4-7v7"/>'
  };
  return '<svg class="sj-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + paths[name] + '</svg>';
}
