import sys, numpy as np

class MathX:
    @staticmethod
    def fit(value) -> int:
        if value < -2147483648 or value > 2147483647: raise Exception('pak index')
        return int(value)

# Calculates the minimum and maximum values of a 2D array.
def getExtrema(source: np.ndarray) -> tuple[float, float]:
    min0 = sys.float_info.max; max0 = sys.float_info.min
    for s in np.nditer(source): min0 = min(min0, s); max0 = max(max0, s)
    return (min0, max0)

def changeRange(x: float, min0: float, max0: float, min1: float, max1: float) -> float:
    r0 = max0 - min0; r1 = max1 - min1; p0 = (x - min0) / r0 if r0 != 0.0 else 0.0
    return min1 + (p0 * r1)
