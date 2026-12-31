import { AbsoluteFill, Easing, Img, interpolate, staticFile, useCurrentFrame } from 'remotion';

// Seconds after the scene start. The tick sound of the pipeline plays at CLICK_SECONDS (make-videos.ps1).
const CAMERA_SECONDS = 0.5;
const CURSOR_START_SECONDS = 0.05;
const CLICK_SECONDS = 0.35;
const RIPPLE_SECONDS = 0.45;
const HIGHLIGHT_FADE_SECONDS = 0.15;
const CAPTION_FADE_SECONDS = 0.25;
const HIGHLIGHT_YELLOW = '#ffd400';
// Without a cursor start point the cursor comes in from below right of the clicked element (window pixels).
const CURSOR_ENTRY_OFFSET = { x: 260, y: 180 };
const HIGHLIGHT_PADDING = 6;

const ease = Easing.bezier(0.33, 0, 0.2, 1);

function lerp(from, to, amount) {
  return from + (to - from) * amount;
}

function Caption({ text, layout, opacity, shift }) {
  return (
    <div
      style={{
        position: 'absolute',
        top: layout.captionTop,
        left: layout.captionCenter - layout.captionWidth / 2,
        width: layout.captionWidth,
        textAlign: 'center',
        opacity,
        transform: `translateY(${shift}px)`,
      }}
    >
      <span
        style={{
          display: 'inline-block',
          padding: '10px 22px',
          backgroundColor: layout.boxColor,
          color: 'white',
          fontFamily: "'Segoe UI', sans-serif",
          fontWeight: 700,
          fontSize: layout.fontSize,
          lineHeight: 1.33,
        }}
      >
        {text}
      </span>
    </div>
  );
}

function Cursor({ x, y, size, pressed }) {
  return (
    <svg
      width={size}
      height={size * 1.5}
      viewBox="0 0 22 33"
      style={{
        position: 'absolute',
        left: x,
        top: y,
        overflow: 'visible',
        transformOrigin: '0 0',
        transform: `scale(${pressed ? 0.85 : 1})`,
        filter: 'drop-shadow(2px 3px 2px rgba(0,0,0,0.45))',
      }}
    >
      <path d="M0 0 L0 28 L7 21 L12 33 L17 31 L12 19 L22 19 Z" fill="white" stroke="black" strokeWidth="1.6" strokeLinejoin="round" />
    </svg>
  );
}

// One captured window frame (or a plain picture) with a caption: the camera glides from the crop of the scene before
// to this scene's crop (both in window pixels, computed by Get-SceneGeometry in video-lib.ps1), the cursor travels to
// the clicked element and clicks.
export function Scene({ scene, layout, fps, fadeSeconds, fromCrop, fromPoint, captionChanged }) {
  // Frame 0 is the start of the cross-fade, so scene time 0 is fadeSeconds later.
  const seconds = useCurrentFrame() / fps - fadeSeconds;
  const area = scene.area;

  const cameraAmount = fromCrop ? ease(interpolate(seconds, [0, CAMERA_SECONDS], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' })) : 1;
  const start = fromCrop ?? scene.crop;
  const crop = {
    x: lerp(start.x, scene.crop.x, cameraAmount),
    y: lerp(start.y, scene.crop.y, cameraAmount),
    width: lerp(start.width, scene.crop.width, cameraAmount),
    height: lerp(start.height, scene.crop.height, cameraAmount),
  };
  const scale = Math.min(area.width / crop.width, area.height / crop.height);
  const draw = {
    width: crop.width * scale,
    height: crop.height * scale,
  };
  draw.left = area.left + (area.width - draw.width) / 2;
  draw.top = area.top + (area.height - draw.height) / 2;
  const toDrawX = (windowX) => draw.left + (windowX - crop.x) * scale;
  const toDrawY = (windowY) => draw.top + (windowY - crop.y) * scale;

  const captionAmount = captionChanged ? interpolate(seconds, [0, CAPTION_FADE_SECONDS], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' }) : 1;

  const box = scene.highlight;
  const showCursor = scene.click && box;
  let cursor = null;
  let ripple = null;
  if (showCursor) {
    const target = { x: box.x + Math.min(box.width / 2, 120), y: box.y + box.height / 2 };
    const origin = fromPoint ?? { x: target.x + CURSOR_ENTRY_OFFSET.x, y: target.y + CURSOR_ENTRY_OFFSET.y };
    const travel = ease(interpolate(seconds, [CURSOR_START_SECONDS, CLICK_SECONDS - 0.05], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' }));
    const point = { x: lerp(origin.x, target.x, travel), y: lerp(origin.y, target.y, travel) };
    const pressed = seconds >= CLICK_SECONDS && seconds < CLICK_SECONDS + 0.12;
    const cursorSize = layout.fontSize * 0.75;
    cursor = <Cursor x={toDrawX(point.x)} y={toDrawY(point.y)} size={cursorSize} pressed={pressed} />;
    const rippleAmount = interpolate(seconds, [CLICK_SECONDS, CLICK_SECONDS + RIPPLE_SECONDS], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });
    if (rippleAmount > 0 && rippleAmount < 1) {
      const radius = lerp(cursorSize * 0.3, cursorSize * 1.8, rippleAmount);
      ripple = (
        <div
          style={{
            position: 'absolute',
            left: toDrawX(target.x) - radius,
            top: toDrawY(target.y) - radius,
            width: radius * 2,
            height: radius * 2,
            borderRadius: '50%',
            border: `${Math.max(3, layout.fontSize / 12)}px solid ${HIGHLIGHT_YELLOW}`,
            opacity: 1 - rippleAmount,
          }}
        />
      );
    }
  }

  const highlightOpacity = interpolate(seconds, [0.1, 0.1 + HIGHLIGHT_FADE_SECONDS], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });

  return (
    <AbsoluteFill>
      <Caption text={scene.caption} layout={layout} opacity={captionAmount} shift={(1 - captionAmount) * -14} />
      <div
        style={{
          position: 'absolute',
          left: draw.left,
          top: draw.top,
          width: draw.width,
          height: draw.height,
          overflow: 'hidden',
          boxShadow: '8px 8px 0 rgba(0,0,0,0.353)',
        }}
      >
        <Img
          src={staticFile(scene.image)}
          style={{
            position: 'absolute',
            left: -crop.x * scale,
            top: -crop.y * scale,
            width: scene.imageWidth * scale,
            height: scene.imageHeight * scale,
          }}
        />
        {box ? (
          <div
            style={{
              position: 'absolute',
              boxSizing: 'border-box',
              left: (box.x - crop.x) * scale - HIGHLIGHT_PADDING,
              top: (box.y - crop.y) * scale - HIGHLIGHT_PADDING,
              width: box.width * scale + 2 * HIGHLIGHT_PADDING,
              height: box.height * scale + 2 * HIGHLIGHT_PADDING,
              border: `6px solid ${HIGHLIGHT_YELLOW}`,
              backgroundColor: 'rgba(255,212,0,0.176)',
              opacity: highlightOpacity,
            }}
          />
        ) : null}
      </div>
      {ripple}
      {cursor}
    </AbsoluteFill>
  );
}
