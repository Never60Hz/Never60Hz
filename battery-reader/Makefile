# Cross-build on Linux: apt install g++-mingw-w64-x86-64 ; make ; make test (tests also need wine)
CXX      := x86_64-w64-mingw32-g++-win32
CXXFLAGS := -std=c++17 -O2 -Wall -Wno-missing-field-initializers -municode -D_WIN32_WINNT=0x0A00 -DWINVER=0x0A00 \
            -DUNICODE -D_UNICODE -ffunction-sections -fdata-sections
LDFLAGS  := -municode -static -s -Wl,--gc-sections,--dynamicbase,--nxcompat,--high-entropy-va,--no-insert-timestamp
LIBS     := -lhid -lsetupapi -lcfgmgr32 -lole32 -loleaut32 -lwinhttp -luuid -lruntimeobject
SRC      := $(sort $(wildcard src/*.cpp src/upstream/*.cpp src/upstream/drivers/*.cpp))
OBJ      := $(SRC:%.cpp=build/%.o)

bin/battery-reader.exe: $(OBJ)
	@mkdir -p bin
	$(CXX) $(LDFLAGS) $^ -o $@ $(LIBS)

build/%.o: %.cpp $(wildcard src/*.h src/*.inc src/upstream/*.h src/upstream/drivers/*.h)
	@mkdir -p $(dir $@)
	$(CXX) $(CXXFLAGS) -c $< -o $@

clean:
	rm -rf build

test: bin/battery-reader.exe
	sh tests/run.sh

.PHONY: clean test
