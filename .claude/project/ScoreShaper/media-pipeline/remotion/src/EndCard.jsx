import { AbsoluteFill, interpolate, useCurrentFrame, useVideoConfig } from 'remotion';

const END_CARD_YELLOW = '#f5c518';
const RISE_SECONDS = 0.6;
const RISE_PIXELS = 24;

// The last scene: the call to action and the program name on the navy background. Sizes come from Export-EndCardStill's
// numbers (title size and top), passed in the scene by remotion-lib.ps1.
export function EndCard({ scene, layout, fadeSeconds }) {
  const { fps } = useVideoConfig();
  const seconds = useCurrentFrame() / fps - fadeSeconds;
  const amount = interpolate(seconds, [0, RISE_SECONDS], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });
  return (
    <AbsoluteFill>
      <div
        style={{
          position: 'absolute',
          top: scene.titleTop + (1 - amount) * RISE_PIXELS,
          left: layout.captionCenter - layout.captionWidth / 2,
          width: layout.captionWidth,
          textAlign: 'center',
          fontFamily: "'Segoe UI', sans-serif",
          lineHeight: 1.33,
          opacity: amount,
        }}
      >
        <div style={{ color: 'white', fontWeight: 700, fontSize: scene.titleSize }}>{scene.text}</div>
        <div style={{ color: END_CARD_YELLOW, fontSize: scene.titleSize * 0.5, marginTop: 30 }}>ScoreShaper for Windows</div>
      </div>
    </AbsoluteFill>
  );
}
