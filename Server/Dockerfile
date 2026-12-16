# Snowman Imprection lobby server
FROM node:22-alpine
WORKDIR /app
COPY package.json lobby-server.js ./
ENV DATA_DIR=/data
VOLUME /data
EXPOSE 7777/tcp 7778/udp
USER node
HEALTHCHECK --interval=30s --timeout=3s CMD node -e "require('net').connect(process.env.TCP_PORT||7777,'127.0.0.1').on('connect',function(){this.end();process.exit(0)}).on('error',()=>process.exit(1))"
CMD ["node", "lobby-server.js"]
