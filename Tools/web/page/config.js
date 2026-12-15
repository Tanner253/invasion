// config.js - where this copy of INVASION finds its server. A deploy edits this one file.
//
//   api    Where the ranked API is: the page calls api + '/api/...'.
//          ''    the same origin as the page
//          'https://api.example.com'   another host (it must list this page in HORDE_ORIGINS)
//          null  online play is not switched on: RANKED, LEADERBOARD and CO-OP say so and do nothing
//   relay  Where the co-op relay is.
//          ''    the same host as the page, path /relay, ws or wss by the page's scheme
//          'wss://relay.example.com/relay'   another host
//   build  The id of this build. The server issues tickets only for builds it lists (HORDE_BUILDS),
//          and co-op players must all have the same one.
window.HORDE = { api: '', relay: '', build: 'inv1' };
