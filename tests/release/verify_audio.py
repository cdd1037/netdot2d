"""Compare captured mixer output to an independently calculated resampled WAV sum and loop period."""
from pathlib import Path
import math,struct,sys,wave
w=Path(sys.argv[1])
a=(w/'jit.f32').read_bytes()
assert a==(w/'native.f32').read_bytes()
pcm=struct.unpack('<30720f',a)
assert pcm[::2]==pcm[1::2]
left=pcm[::2]
with wave.open(str(w/'GodotDemo/assets/hit.wav')) as wav:
    assert (wav.getnchannels(),wav.getsampwidth(),wav.getframerate())==(1,2,32000)
    source=wav.readframes(wav.getnframes())
samples=struct.unpack(f'<{len(source)//2}h',source)
# Vorbis is 5760 frames at 48 kHz; the demo loops from frame 960.
period=4800
loop_error=max(abs(left[i]-left[i+period]) for i in range(5760,len(left)-period))
# Subtract the same music phase after both WAV voices have finished.
difference=[]
for i in range(1000,2880):
    frame=i*32000/48000
    j=int(frame);frac=frame-j
    sample=(samples[j]+frac*(samples[min(j+1,len(samples)-1)]-samples[j]))/32768
    expected=2*10**(-6/20)*sample
    difference.append(abs(left[i]-left[i+period]-expected))
err=max(difference)
assert loop_error<1e-6 and err<1e-5,(loop_error,err)
assert max(abs(x) for x in left[5760:])>0.01
for engine in ('official','jit','native'):
    lines=[l for l in (w/f'{engine}.log').read_text().splitlines() if l.startswith('AUDIO_TRACE finished')]
    assert sorted(lines)==['AUDIO_TRACE finished One','AUDIO_TRACE finished Two'], (engine,lines)
    assert 'unexpected' not in (w/f'{engine}.log').read_text()
for engine in ('jit','native'):
    assert 'frames=15360 active=1' in (w/f'{engine}.log').read_text()
print(f'JIT/AOT PCM identical; audible loop period error {loop_error:.2e}; 2-voice PCM sum error {err:.2e}')
print('SDL dummy output drained, both WAV Finished signals fired once, stopped voice did not fire')
