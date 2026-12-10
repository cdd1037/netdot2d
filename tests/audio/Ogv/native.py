"""Check native .ogg compatibility and multiplexed OGV decode without a window."""
from array import array
import ctypes as c
from pathlib import Path
import os
import sys

I = c.POINTER(c.c_int)
D = c.POINTER(c.c_double)
F = c.POINTER(c.c_float)
V = c.c_void_p


def api(lib, name, result, *args):
    f = getattr(lib, 's2_' + name)
    f.restype, f.argtypes = result, args
    return f


def decode(read, handle):
    block = (c.c_float * 1024)()
    pcm = array('f')
    while n := read(handle, block, 2, 512):
        pcm.extend(block[:2*n])
    return pcm


w = Path(sys.argv[1])
contents = (w/'audio.ogg').read_bytes()
source = c.create_string_buffer(contents)
baseline = None
for mode, directory in zip(('stb', 'vorbis', 'ogv'), sys.argv[2:], strict=True):
    lib = c.CDLL(str(Path(directory)/'libnetdot2d.so'), mode=os.RTLD_LOCAL)
    start = api(lib, 'vorbis_open', V, V, c.c_int, I, I, I)
    read = api(lib, 'vorbis_read', c.c_int, V, F, c.c_int, c.c_int)
    seek = api(lib, 'vorbis_seek', c.c_int, V, c.c_uint)
    close = api(lib, 'vorbis_close', None, V)
    rate, channels, frames = c.c_int(), c.c_int(), c.c_int()
    out = (c.byref(rate), c.byref(channels), c.byref(frames))
    handle = start(source, len(contents), *out)
    assert handle and (rate.value, channels.value, frames.value) == (44100, 2, 88200), mode
    pcm = decode(read, handle)
    assert len(pcm) == 176400 and max(pcm) > .05, mode
    block = (c.c_float * 1024)()
    assert seek(handle, 13330) and read(handle, block, 2, 512) == 512
    assert max(abs(a-b) for a, b in zip(block, pcm[26660:27684], strict=True)) < .00005, mode
    close(handle)
    if baseline is None:
        baseline = pcm
    else:
        assert max(abs(a-b) for a, b in zip(pcm, baseline, strict=True)) < .00005, mode
    if mode != 'ogv':
        assert not hasattr(lib, 's2_ogv_open_v2'), mode
        continue

    assert not hasattr(lib, 's2_ogv_open_audio')
    open_video = api(lib, 'ogv_open_v2', V, c.c_char_p, c.c_int, I, I, I, I)
    read_audio = api(lib, 'ogv_read_audio', c.c_int, V, F, c.c_int)
    step = api(lib, 'ogv_next', c.c_int, V, D, D)
    rgba = api(lib, 'ogv_rgba', c.c_int, V, V, c.c_int)
    close_video = api(lib, 'ogv_close', None, V)
    clips = [(name, 'reference.rgba', 96, 64, 20, audio) for name, audio in
             (('av.ogv', True), ('av.ogv', False), ('silent.ogv', True))]
    clips += [(fmt+'.ogv', fmt+'.rgba', 94, 62, 4, True) for fmt in ('yuv420p', 'yuv422p', 'yuv444p')]
    for name, reference_name, expected_width, expected_height, expected_frames, audio in clips:
        reference = (w/reference_name).read_bytes()
        path = os.fsencode(w/name)
        width, height = c.c_int(), c.c_int()
        video = open_video(path, audio, c.byref(width), c.byref(height), c.byref(rate), c.byref(channels))
        assert video and (width.value, height.value) == (expected_width, expected_height)
        has_audio = name == 'av.ogv' and audio
        assert (rate.value, channels.value) == ((44100, 2) if has_audio else (0, 0))
        decoded_audio = array('f')
        pts, duration = c.c_double(), c.c_double()
        pixels = c.create_string_buffer(expected_width*expected_height*4)
        n = 0
        while (status := step(video, c.byref(pts), c.byref(duration))) > 0:
            assert abs(pts.value - n/10) < 1e-8 and abs(duration.value - .1) < 1e-8
            assert rgba(video, pixels, len(pixels))
            expect = reference[n*len(pixels):(n+1)*len(pixels)]
            assert len(expect) == len(pixels)
            error = sum(abs(a-b) for a, b in zip(pixels.raw, expect, strict=True))/len(pixels)
            assert error < 4, (name, n, error)
            n += 1
            if has_audio:
                # Exercise both consumers against the same handle and interleaved pages.
                count = read_audio(video, block, 512)
                assert count > 0, (name, n, count)
                decoded_audio.extend(block[:2*count])
        assert status == 0 and n == expected_frames, (name, status, n)
        while (count := read_audio(video, block, 512)) > 0:
            decoded_audio.extend(block[:2*count])
        assert count == 0
        if has_audio:
            assert decoded_audio == pcm, (name, len(decoded_audio), len(pcm))
        else:
            assert not decoded_audio
        close_video(video)

    # Put all video data pages before the audio data pages, without changing
    # serial numbers, sequence numbers or page CRCs.
    data = (w/'skew-source.ogv').read_bytes()
    header_pages, video_pages, audio_pages = [], [], []
    video_serial = None
    pos = 0
    while pos < len(data):
        assert data[pos:pos+4] == b'OggS'
        tail = pos + 27 + data[pos+26]
        end = tail + sum(data[pos+27:tail])
        serial = data[pos+14:pos+18]
        page = data[pos:end]
        is_header = data[pos+6:pos+14] == bytes(8)
        if is_header:
            if data[tail:tail+7] == b'\x80theora':
                video_serial = serial
            header_pages.append(page)
        elif serial == video_serial:
            video_pages.append(page)
        else:
            audio_pages.append(page)
        pos = end
    assert video_serial and audio_pages and sum(map(len, video_pages)) > 1024*1024
    # Swap BOS pages as well so discovery cannot assume Theora appears first.
    assert len(header_pages) >= 2 and all(page[5] & 2 for page in header_pages[:2])
    header_pages[0], header_pages[1] = header_pages[1], header_pages[0]
    skew = w/'skew.ogv'
    skew.write_bytes(b''.join(header_pages + video_pages + audio_pages))
    handle = open_video(os.fsencode(skew), 1, c.byref(width), c.byref(height), c.byref(rate), c.byref(channels))
    assert handle and (width.value, height.value, rate.value, channels.value) == (960, 540, 44100, 1)
    assert read_audio(handle, block, 512) == -2, 'expected blocked audio without draining video'
    video_done = audio_done = False
    pictures = samples = 0
    for _ in range(1600):
        if not video_done:
            status = step(handle, c.byref(pts), c.byref(duration))
            assert status in (-2, 0, 1)
            pictures += status == 1
            video_done = status == 0
        if not audio_done:
            count = read_audio(handle, block, 512)
            assert count >= 0 or count == -2
            samples += max(count, 0)
            audio_done = count == 0
        if video_done and audio_done:
            break
    assert video_done and audio_done and (pictures, samples) == (120, 44100), (pictures, samples)
    close_video(handle)


    # The physically present tail must not rescue a truncated logical entry.
    open_slice = api(lib, 'ogv_open_slice', V, c.c_char_p, c.c_int64, c.c_int64, c.c_int, I, I, I, I)
    clip = (w/'silent.ogv').read_bytes()
    prefix = b'offset before video'
    container = w/'video-slice.bin'
    container.write_bytes(prefix + clip)
    dimensions = tuple(map(c.byref, (width, height, rate, channels)))
    for trim, expected in ((0, 0), (1, -1)):
        handle = open_slice(os.fsencode(container), len(prefix), len(clip)-trim, 0, *dimensions)
        assert handle
        frames_read = 0
        while (status := step(handle, c.byref(pts), c.byref(duration))) > 0:
            frames_read += 1
        assert status == expected and (trim or frames_read == 20), (trim, status, frames_read)
        close_video(handle)
    assert not open_slice(os.fsencode(container), len(prefix), len(clip)+1, 0, *dimensions)
print('PASS native stereo PCM and seek, OGV A/V and silent decode vs FFmpeg, shared-demux backpressure')
