from datetime import datetime

class Logger:
    options = None
    logger = None

    @staticmethod
    def Init(opts = None) -> None:
        Logger.options = opts or True
        Logger.logger = True

    @staticmethod
    def WriteLine(format: str, *args) -> None:
        if Logger.options is None or Logger.logger is None:
            raise Exception("Logger isn't initialized!")
        print(format % args if args else format)
