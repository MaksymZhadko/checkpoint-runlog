const ICONS = {
 grid:'<rect x="3" y="3" width="7" height="7" rx="1.4"/><rect x="14" y="3" width="7" height="7" rx="1.4"/><rect x="3" y="14" width="7" height="7" rx="1.4"/><rect x="14" y="14" width="7" height="7" rx="1.4"/>',
 library:'<rect x="3" y="4" width="4" height="16" rx="1"/><rect x="9" y="4" width="4" height="16" rx="1"/><path d="m15 6 4-1 3 14-4 1z"/>',
 trophy:'<path d="M8 4h8v5c0 4-2 6-4 6s-4-2-4-6zM8 6H4v2c0 3 2 4 5 4m7-6h4v2c0 3-2 4-5 4m-3 3v4m-4 2h8m-6-2h4"/>',
 flag:'<path d="M5 21V4m0 1c5-5 9 5 15 0v10c-6 5-10-5-15 0"/>',
 timer:'<circle cx="12" cy="14" r="7.5"/><path d="M9 2h6m-3 0v4m5.5 2.5L20 6m-8 8 3-3"/>',
 pulse:'<path d="M2 13h5l3-8 4 14 3-8 2 2h3"/>',plus:'<path d="M12 5v14M5 12h14"/>',
 book:'<path d="M3 4c4-1 6 0 9 2 3-2 5-3 9-2v15c-3-1-6 0-9 2-3-2-6-3-9-2zm9 2v15"/>',
 device:'<rect x="2.5" y="4" width="19" height="13" rx="2"/><path d="M12 17v3m-4 1h8"/>',
 down:'<path d="m7 10 5 5 5-5"/>',right:'<path d="m9 6 6 6-6 6"/>', left:'<path d="m15 6-6 6 6 6"/>',
 plusbox:'<rect x="3" y="3" width="18" height="18" rx="3"/><path d="M12 7v10M7 12h10"/>',
 bolt:'<path d="m14 2-10 12h7l-1 8 10-13h-7z"/>',game:'<path d="M8 6h8c3 0 4 3 5 7l1 4c0 3-3 4-5 2l-3-3h-4l-3 3c-2 2-5 1-5-2l1-4c1-4 2-7 5-7zM6 11h5m-2.5-2.5v5m7.5-2.5h.1m2 2h.1"/>',
 play:'<path d="m7 4 13 8-13 8z" fill="currentColor" stroke="none"/>', pause:'<path d="M8 5v14m8-14v14" stroke-width="4"/>',reset:'<path d="M4 10a8 8 0 1 1 1 8M4 4v6h6"/>',
 check:'<path d="m4 12 5 5L20 6"/>',target:'<circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="3"/>',settings:'<path d="M3 6h11m4 0h3M3 12h3m4 0h11M3 18h9m4 0h5"/><circle cx="16" cy="6" r="2"/><circle cx="8" cy="12" r="2"/><circle cx="14" cy="18" r="2"/>',
 x:'<path d="m6 6 12 12M18 6 6 18"/>',menu:'<path d="M3 6h18M3 12h18M3 18h18"/>',cloud:'<path d="M7 18h10a4 4 0 0 0 1-8 6 6 0 0 0-11-1 4.5 4.5 0 0 0 0 9z"/>',
 save:'<path d="M4 4h13l3 3v13H4zM8 4v6h8V4M8 20v-7h8v7"/>',layers:'<path d="m12 3 9 5-9 5-9-5zM3 12l9 5 9-5M3 16l9 5 9-5"/>',
 star:'<path d="m12 3 3 6 7 1-5 5 1 7-6-3-6 3 1-7-5-5 7-1z"/>', train:'<rect x="5" y="3" width="14" height="14" rx="3"/><path d="M5 10h14m-7-6v6m-4 3h.1m8 0h.1m-8 4-3 4m11-4 3 4M7 19h10"/>',
 waves:'<path d="M2 8q3-3 6 0t6 0 6 0M2 13q3-3 6 0t6 0 6 0M2 18q3-3 6 0t6 0 6 0"/>',shield:'<path d="m12 3 8 3v6q0 6-8 10-8-4-8-10V6z"/>',
 edit:'<path d="m4 16-1 5 5-1L20 8l-4-4zM13 7l4 4"/>',clock:'<circle cx="12" cy="12" r="9"/><path d="M12 6v6l4 2"/>',bookmark:'<path d="M6 3h12v18l-6-4-6 4z"/>',
 download:'<path d="M12 3v11m-4-4 4 4 4-4M4 15v5h16v-5"/>',upload:'<path d="M12 15V4m-4 4 4-4 4 4M4 15v5h16v-5"/>',search:'<circle cx="10" cy="10" r="6"/><path d="m15 15 6 6"/>',route:'<circle cx="5" cy="6" r="2"/><circle cx="19" cy="18" r="2"/><path d="M7 6h8a3 3 0 0 1 0 6H9a3 3 0 0 0 0 6h8"/>',switch:'<path d="M3 7h15l-3-3m6 13H6l3 3"/>',external:'<path d="M12 5h7v7m0-7L9 15m0-9H4v14h14v-5"/>',user:'<circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/>'
};
function icon(key,size=20){return '<svg class="icon" aria-hidden="true" width="'+size+'" height="'+size+'" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round">'+(ICONS[key]||ICONS.trophy)+'</svg>'}
