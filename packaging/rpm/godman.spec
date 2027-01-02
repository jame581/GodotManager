# The binary must reach the package exactly as it was built and tested.
%global debug_package %{nil}
%global __os_install_post %{nil}
%global _build_id_links none
# Readable by every supported distribution, whichever one builds the package.
%global _binary_payload w7.xzdio

Name:           godman
Version:        %{_version}
Release:        1%{?dist}
Summary:        Install, manage, and activate Godot Engine builds
License:        MIT AND CC-BY-4.0
URL:            https://github.com/jame581/GodotManager
Source0:        https://github.com/jame581/GodotManager/releases/download/v%{version}/%{name}-linux-x64-%{version}.tar.gz
Source1:        https://raw.githubusercontent.com/jame581/GodotManager/v%{version}/LICENSE

ExclusiveArch:  x86_64
AutoReqProv:    no

# Named by library, because Fedora and openSUSE call the packages differently. OpenSSL is
# loaded at run time, so no tool would find that dependency.
Requires:       libc.so.6(GLIBC_2.34)(64bit)
Requires:       libssl.so.3()(64bit)
Requires:       ca-certificates

%description
godman is a console and TUI tool to install, manage, and activate Godot Engine
builds (Standard and .NET), for one user or for everyone on the machine.

%prep
# The release tarball is flat (tar -czf ... -C publish .), so unpack it into
# a directory of our own.
%setup -q -c
cp %{SOURCE1} .

%install
install -Dm 755 %{name} %{buildroot}%{_bindir}/%{name}

# Godot builds are not listed, and no script touches them: they stay when godman is removed.
%files
%license LICENSE
%{_bindir}/%{name}

%changelog
