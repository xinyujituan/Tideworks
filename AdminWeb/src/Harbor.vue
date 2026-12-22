<template>
  <svg class="harbor" viewBox="0 0 800 700" fill="none" aria-hidden="true" preserveAspectRatio="xMidYMid slice">
    <defs>
      <linearGradient id="sky" x1=".3" y1=".1" x2=".7" y2=".85" gradientUnits="objectBoundingBox">
        <stop stop-color="#173744"/><stop offset="1" stop-color="#286371"/>
      </linearGradient>
      <linearGradient id="sun" x1="0" y1="0" x2="0" y2="1">
        <stop stop-color="#ffbe77"/><stop offset="1" stop-color="#ef7550"/>
      </linearGradient>
      <pattern id="water" width="87" height="42" patternUnits="userSpaceOnUse">
        <path d="M4 6h17m22 13h32M17 31h20" stroke="#b8e1d5" stroke-width=".9" opacity=".26"/>
      </pattern>
      <pattern id="grid" width="42" height="42" patternUnits="userSpaceOnUse">
        <path d="M0 42V0H42" stroke="#79abaf" stroke-width=".9" opacity=".32"/>
      </pattern>
      <pattern id="windows" width="12" height="9" patternUnits="userSpaceOnUse">
        <path d="M0 4h8" stroke="#c7e9d4" stroke-width="3" opacity=".75"/>
      </pattern>
      <g id="turbine">
        <path d="M-4 158 -1 0h2l4 158" fill="#b7d3c5"/>
        <path d="M0 0 8-20 59-63 16-13ZM0 0-22-2-84-31-17-12ZM0 0 12 17 27 86 6 26Z" fill="#dce6ce"/>
        <circle r="5" fill="#f47849" stroke="#234955" stroke-width="2"/>
      </g>
      <g id="pylon">
        <path d="M0 0v110m18-110v110M0 0l18 24L0 47l18 24-18 24" stroke="#112f3a" stroke-width="3"/>
        <path d="M-3 0v-14h24V0" fill="#cd6543"/>
      </g>
    </defs>
    <path fill="url(#sky)" d="M0 0h800v700H0z"/>
    <path fill="url(#grid)" d="M0 0h800v700H0z"/>
    <path v-for="i in 11" :key="i" :transform="'translate(' + i*5 + ' ' + i*8 + ')'"
          d="M-160 179q132 48 273 3t156-158q34-62 130-73" fill="none" stroke="#75acaf" stroke-width=".7" opacity=".26"/>
    <g stroke="#a4c7b9" opacity=".36">
      <circle cx="594" cy="282" r="180" stroke-dasharray="1 10" stroke-width="4"/>
      <circle cx="594" cy="282" r="172"/><circle cx="594" cy="282" r="142" stroke-dasharray="2 8"/>
      <path d="M398 282h394M594 86v392" stroke-width=".8"/>
    </g>
    <circle cx="594" cy="282" r="110" fill="url(#sun)"/>
    <path d="M465 307h235m-231 8h250m-275 7h274m-243 11h253M487 349h209" stroke="#2e606b" stroke-width="2"/>
    <g stroke="#d2dec8" opacity=".73">
      <path d="M11 235h125m-44 4h156m365-6h171M258 272h38m30 0h70M87 180h101m492-36h86"/>
      <path d="M660 199l10 3 7-6M634 190l5 2 8-4m-44-25 9 3 7-5" stroke-width="2"/>
    </g>
    <path d="M0 358l119-35 74-22 51 13 96-35 89 46 65-4 68 53 113-16 125-62v132H0Z" fill="#3a727b"/>
    <path d="M0 372l66-14 123-24 111 57 166-25 139 13 100 6 95-43v84H0Z" fill="#21515e"/>
    <path d="M0 403h800v297H0z" fill="#235963"/>
    <path d="M0 403h800v297H0z" fill="url(#water)"/>
    <path d="M382 419h352m-294 7h283m-180 18h85m-93 16h116m-36 24h76m-46 37h142m-640 13h289m-348 48h191" stroke="#f5ab6e" opacity=".75" stroke-width="2"/>
    <use href="#turbine" transform="translate(212 273) scale(.78)"/>
    <use href="#turbine" transform="translate(98 306) scale(.62)"/>
    <use href="#turbine" transform="translate(733 320) scale(.55)"/>
    <g stroke="#0f3542" stroke-width="2">
      <path d="M-20 398q180 50 355-86M650 397q104 33 200-27"/>
      <path d="M-10 416h201m362-10h252" stroke-width="7"/>
    </g>
    <use href="#pylon" transform="translate(127 396) scale(.55)"/>
    <use href="#pylon" transform="translate(659 391) scale(.5)"/>
    <path d="M148 410 425 352 646 425 489 486 277 482 148 451Z" fill="#0d2e39"/>
    <path d="M148 410 425 352 646 425 477 461 265 451Z" fill="#548893"/>
    <path d="M174 411 421 363 615 424 461 451 268 444Z" fill="#9eb1a9"/>
    <path d="M159 422 264 458 477 468 644 433m-470-8 91 31" stroke="#e47b52" stroke-width="4"/>
    <g stroke="#799ca3" stroke-width="2">
      <path d="M223 450v16m24-10v13m31-6v18m34-16v18m125-12v17m68-25v21m34-28v18m30-23v15"/>
    </g>
    <path d="M257 377l58-15 83 15-7 53-68 10-66-23z" fill="#193c48"/>
    <path d="M258 375 316 362 377 374 323 389Z" fill="#dbdac2"/>
    <path d="M257 377l66 14v39l-66-17z" fill="#b5bfab"/>
    <path d="M259 384l65 16 51-14" stroke="#c7603f" stroke-width="6"/>
    <path d="M266 401l48 12" stroke="#1d3d48" stroke-width="11" stroke-dasharray="5 3"/>
    <g>
      <path d="M359 399V270l14-40h58l19 39v131l-44 17z" fill="#112f3e"/>
      <path d="M360 399V271l29-28 17 33v141z" fill="#c8ceb8"/>
      <path d="M370 304h26v76h-26z" fill="#1f5160"/>
      <path d="M374 310h19v64h-19z" fill="url(#windows)"/>
      <path d="M414 294h27v95h-27z" fill="url(#windows)" opacity=".6"/>
      <path d="M344 248v-19l42-30h33l43 30v19l-56 23z" fill="#102f3b"/>
      <path d="M345 243v-13l61 13 55-14v15l-55 17Z" fill="#e97948"/>
      <path d="M343 226l49-26 26 3 44 23-57 14Z" fill="#d8d7bf"/>
      <path d="M376 220V192h46v28l-23 9z" fill="#142f3a"/>
      <path d="M380 198h37" stroke="#ffac68" stroke-width="6"/>
      <path d="M399 192V100m0 64 31-2v25m-33-42h-18v33" stroke="#dae2cc" stroke-width="3"/>
      <path d="M398 108l-45 12 45 12" fill="#ff7645"/>
      <circle cx="399" cy="98" r="4" fill="#ff9259"/>
      <path d="M352 265l53 15 55-17" stroke="#f0e7cb" stroke-width="4"/>
    </g>
    <path d="M449 353 525 330 562 351 549 425 475 442 448 432Z" fill="#102f3b"/>
    <path d="M449 353 525 330 562 351 476 373Z" fill="#e4dec4"/>
    <path d="M449 353 476 373v68l-27-10Z" fill="#ce6843"/>
    <path d="M484 378 550 360 546 395 484 413Z" fill="url(#windows)"/>
    <path d="M446 332h42v-54h6v54h36v5h-84Z" fill="#183843"/>
    <path d="M495 276c-9 20-24 35-42 46l42 3zm5 15c17 10 34 17 53 22l-53 10z" fill="#f48854"/>
    <path d="M-15 495 91 442l63 11 19 38 127 30 31 43 167-2 94 18 222-43v163H-15Z" fill="#123944"/>
    <path d="M-16 544 75 511l97-11 51 36 166 44 87 62 263-89 81 3v148H-16Z" fill="#102d39"/>
    <path d="M800 443 666 478 617 522 463 548 428 586 283 608 194 645 45 638" stroke="#4c7881" stroke-width="1.5" stroke-dasharray="4 8"/>
    <path d="M0 584h164l21 11h97m292 30h226" stroke="#375560" stroke-width="1"/>
    <circle cx="463" cy="548" r="5" stroke="#e79662" stroke-width="2"/>
  </svg>
</template>
