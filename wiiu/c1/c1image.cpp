#include "c1driver.h"
#include "c1image.h"

namespace c1
{

namespace
{

bool isNro(const uint8_t* file, uint32_t size)
{
    return size > kC1ProgramHead && sameBytes(file + 0x10, "NRO0", 4);
}

}

Image* openImage(const uint8_t* file, uint32_t size, InflateFn inflate)
{
    if (isNro(file, size))
        return openNro(file, size);
    return openRpl(file, size, inflate);
}

}

uint32_t c1ProgramSize(const uint8_t* head, uint32_t fileSize)
{
    return c1::isNro(head, fileSize) ? c1::le32(head + 0x18) : fileSize;
}
