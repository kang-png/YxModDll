"""Small deterministic GIF fixtures shared by the native and Unity probes."""
from pathlib import Path
from PIL import Image, ImageDraw
import sys


def create(directory):
    root = Path(directory)
    root.mkdir(parents=True, exist_ok=True)
    for name, disposal in [('timing', 2), ('disposal2', 2), ('disposal3', [1, 3, 1])]:
        frames = []
        for index, color in enumerate(['red', 'blue', 'lime']):
            frame = Image.new('RGBA', (48, 32), (0, 0, 0, 0))
            draw = ImageDraw.Draw(frame)
            draw.rectangle((index * 12, index * 6, index * 12 + 11, index * 6 + 10), fill=color)
            frames.append(frame)
        path = root / (name + '.gif')
        frames[0].save(path, save_all=True, append_images=frames[1:], duration=[40, 120, 80],
                       disposal=disposal, loop=2, optimize=True)
        with Image.open(path) as image:
            for index in range(image.n_frames):
                image.seek(index)
                (root / f'{name}-{index}.rgba').write_bytes(image.convert('RGBA').tobytes())
    frames = [Image.new('RGB', (512, 128), color) for color in ['red', 'blue']]
    frames[0].save(root / 'wide.gif', save_all=True, append_images=frames[1:], duration=40, loop=0)
    frames[0].save(root / 'once.gif', save_all=True, append_images=frames[1:], duration=40)
    Image.new('RGB', (48, 32), (210, 95, 55)).save(root / 'clipboard.bmp')
    frames = [Image.new('RGB', (1, 1), (index % 256, index // 256, 0)) for index in range(301)]
    frames[0].save(root / 'too-many.gif', save_all=True, append_images=frames[1:], duration=20)
    Image.new('RGB', (4096, 128), (210, 95, 55)).save(root / 'loose-wide.gif')
    small = (root / 'once.gif').read_bytes()
    (root / 'loose-bytes.gif').write_bytes(small + bytes(8 * 1024 * 1024 + 1024 - len(small)))


if __name__ == '__main__':
    create(sys.argv[1])
